using System.Data;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using ModMove.Application;
using ModMove.Application.Common.Exceptions;
using ModMove.Application.Common.Interfaces;
using ModMove.Application.Common.Interfaces.Persistence;
using ModMove.Application.Features.Users.Commands.MarkNotificationsRead;
using ModMove.Application.Features.Users.Queries.GetMyNotifications;
using ModMove.Domain.Entities;
using ModMove.Domain.Enums;

namespace ModMove.IntegrationTests;

/// <summary>DECISIONS B17: every notification is stored for the bell; GET/POST api/account/notifications.</summary>
public class UserNotificationTests
{
    private static readonly Notification Accepted = new("ORDER_ACCEPTED", "Đơn đã có tài xế", "Tài xế đang đến điểm lấy hàng.",
        new Dictionary<string, string> { ["orderId"] = "7" });

    private static User Customer() => User.Create("Khách", "0900000001", "khach@x.vn", "hash", UserRole.Customer, emailVerified: true);

    private static (INotificationService Service, InMemoryUserNotifications Store, CountingUnitOfWork Uow, CapturingRealtimeNotifier Realtime) Build(User user)
    {
        var store = new InMemoryUserNotifications();
        var uow = new CountingUnitOfWork();
        var realtime = new CapturingRealtimeNotifier();
        var service = new ServiceCollection()
            .AddLogging()
            .AddApplication()
            .AddSingleton<IUserRepository>(new InMemoryUsers(user))
            .AddSingleton<IUserNotificationRepository>(store)
            .AddSingleton<IUnitOfWork>(uow)
            .AddSingleton<IRealtimeNotifier>(realtime)
            .BuildServiceProvider()
            .GetRequiredService<INotificationService>();
        return (service, store, uow, realtime);
    }

    private static ISender Sender(long? signedInUserId, InMemoryUserNotifications store, FakeSql? sql = null) => new ServiceCollection()
        .AddLogging()
        .AddApplication()
        .AddSingleton<IUserNotificationRepository>(store)
        .AddSingleton<ISqlConnectionFactory>(sql ?? new FakeSql())
        .AddSingleton<ICurrentUserService>(new FakeCurrentUser(signedInUserId))
        .AddSingleton<TimeProvider>(new MutableTime(TestApp.Start))
        .BuildServiceProvider()
        .GetRequiredService<ISender>();

    [Fact]
    public async Task Every_notification_is_stored_for_the_user_and_saved()
    {
        var user = Customer();
        var (service, store, uow, _) = Build(user);

        await service.NotifyAsync(user.Id, Accepted, CancellationToken.None);
        await service.NotifyAsync(user.Id, Accepted with { Type = "ORDER_PICKED_UP" }, CancellationToken.None);

        Assert.Equal(["ORDER_ACCEPTED", "ORDER_PICKED_UP"], store.Items.Select(n => n.Type));
        var first = store.Items[0];
        Assert.Equal((user.Id, Accepted.Title, Accepted.Body, false), (first.UserId, first.Title, first.Body, first.IsRead));
        Assert.Equal("""{"orderId":"7"}""", first.DataJson);
        Assert.Equal(2, uow.Saves);
    }

    [Fact]
    public async Task Notification_without_data_keeps_no_json()
    {
        var user = Customer();
        var (service, store, _, _) = Build(user);

        await service.NotifyAsync(user.Id, new Notification("WALLET", "Ví", "Đã cộng tiền."), CancellationToken.None);

        Assert.Null(Assert.Single(store.Items).DataJson);
    }

    [Fact]
    public async Task Still_sent_in_realtime_when_storing_fails()
    {
        var user = Customer();
        var (service, _, uow, realtime) = Build(user);
        uow.ThrowConflictOnSave = true;

        await service.NotifyAsync(user.Id, Accepted, CancellationToken.None);

        Assert.Single(realtime.Sent);
    }

    [Fact]
    public void Overlong_text_is_clipped_to_the_column_size()
    {
        var note = UserNotification.Create(1, "X", new string('a', 500), new string('b', 5000), null);

        Assert.Equal((UserNotification.MaxTitleLength, UserNotification.MaxBodyLength), (note.Title.Length, note.Body.Length));
    }

    [Fact]
    public void Marking_read_keeps_the_first_time()
    {
        var note = UserNotification.Create(1, "X", "t", "b", null);
        var first = TestApp.Start;

        note.MarkRead(first);
        note.MarkRead(first.AddHours(1));

        Assert.Equal(first, note.ReadAt);
        Assert.True(note.IsRead);
    }

    [Fact]
    public async Task Mark_read_clears_only_the_callers_notifications()
    {
        var store = new InMemoryUserNotifications();
        store.Add(UserNotification.Create(1, "A", "t", "b", null));
        store.Add(UserNotification.Create(1, "B", "t", "b", null));
        store.Add(UserNotification.Create(2, "C", "t", "b", null));

        await Sender(1, store).Send(new MarkNotificationsReadCommand());

        Assert.All(store.Items.Where(n => n.UserId == 1), n => Assert.Equal(TestApp.Start, n.ReadAt));
        Assert.False(store.Items.Single(n => n.UserId == 2).IsRead);
    }

    [Fact]
    public async Task Mark_read_needs_a_signed_in_caller() =>
        await Assert.ThrowsAsync<UnauthorizedException>(() => Sender(null, new InMemoryUserNotifications()).Send(new MarkNotificationsReadCommand()));

    [Fact]
    public async Task List_returns_rows_with_data_unread_count_and_asks_only_for_the_callers_rows()
    {
        var sql = new FakeSql { ScalarResult = 3 };
        sql.CustomQuery = (text, _) =>
        {
            var table = new DataTable();
            foreach (var (name, type) in new (string, Type)[]
                     { ("Id", typeof(long)), ("Type", typeof(string)), ("Title", typeof(string)), ("Body", typeof(string)), ("DataJson", typeof(string)), ("CreatedAt", typeof(DateTime)), ("IsRead", typeof(long)) })
                table.Columns.Add(name, type);
            table.Rows.Add(2L, "ORDER_ACCEPTED", "Đơn đã có tài xế", "Đang đến.", """{"orderId":"7"}""", new DateTime(2026, 10, 20, 9, 0, 0), 0L);
            table.Rows.Add(1L, "WALLET", "Ví", "Đã cộng tiền.", DBNull.Value, new DateTime(2026, 10, 20, 8, 0, 0), 1L);
            return table;
        };

        var result = await Sender(7, new InMemoryUserNotifications(), sql).Send(new GetMyNotificationsQuery());

        Assert.Equal(3, result.UnreadCount);
        Assert.Equal([2L, 1L], result.Items.Select(i => i.Id));
        Assert.Equal("7", result.Items[0].Data!["orderId"]);
        Assert.False(result.Items[0].IsRead);
        Assert.Null(result.Items[1].Data);
        Assert.True(result.Items[1].IsRead);
        Assert.Equal(new DateTimeOffset(2026, 10, 20, 9, 0, 0, TimeSpan.Zero), result.Items[0].CreatedAt);
        Assert.Contains("user_id = @UserId", sql.LastSql);
        Assert.Equal(7, Convert.ToInt64(sql.LastParameters["UserId"]));
    }

    [Fact]
    public async Task List_needs_a_signed_in_caller() =>
        await Assert.ThrowsAsync<UnauthorizedException>(() => Sender(null, new InMemoryUserNotifications()).Send(new GetMyNotificationsQuery()));
}
