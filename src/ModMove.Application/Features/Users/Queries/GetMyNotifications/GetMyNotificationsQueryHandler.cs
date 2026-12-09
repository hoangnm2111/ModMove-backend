using System.Text.Json;
using Dapper;
using ModMove.Application.Common;
using ModMove.Application.Common.Interfaces;
using ModMove.Application.Common.Interfaces.Persistence;
using ModMove.Application.Common.Messaging;

namespace ModMove.Application.Features.Users.Queries.GetMyNotifications;

internal sealed class GetMyNotificationsQueryHandler(ISqlConnectionFactory connectionFactory, ICurrentUserService currentUser)
    : IQueryHandler<GetMyNotificationsQuery, MyNotificationsResponse>
{
    /// <summary>The list shows this many; older ones stay in the table but are not sent (no cleanup job yet).</summary>
    private const int Limit = 100;

    private const string ItemsSql = """
        SELECT id AS Id, type AS Type, title AS Title, body AS Body, data_json AS DataJson,
               created_at AS CreatedAt, read_at IS NOT NULL AS IsRead
        FROM user_notifications
        WHERE user_id = @UserId
        ORDER BY created_at DESC, id DESC
        LIMIT @Limit
        """;

    private const string UnreadSql = "SELECT COUNT(1) FROM user_notifications WHERE user_id = @UserId AND read_at IS NULL";

    public async Task<MyNotificationsResponse> Handle(GetMyNotificationsQuery request, CancellationToken cancellationToken)
    {
        var parameters = new { UserId = currentUser.RequireUserId(), Limit };
        using var connection = connectionFactory.CreateConnection();
        var rows = await connection.QueryAsync<Row>(new CommandDefinition(ItemsSql, parameters, cancellationToken: cancellationToken));
        var unread = await connection.ExecuteScalarAsync<int>(new CommandDefinition(UnreadSql, parameters, cancellationToken: cancellationToken));

        var items = rows.Select(r => new NotificationItemResponse(
            r.Id, r.Type, r.Title, r.Body, ParseData(r.DataJson), new DateTimeOffset(DateTime.SpecifyKind(r.CreatedAt, DateTimeKind.Utc)), r.IsRead)).ToList();
        return new MyNotificationsResponse(items, unread);
    }

    private static Dictionary<string, string>? ParseData(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return null;
        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, string>>(json);
        }
        catch (JsonException)
        {
            return null; // a damaged row must not break the whole list
        }
    }

    private sealed class Row
    {
        public long Id { get; init; }
        public string Type { get; init; } = "";
        public string Title { get; init; } = "";
        public string Body { get; init; } = "";
        public string? DataJson { get; init; }
        public DateTime CreatedAt { get; init; }
        public bool IsRead { get; init; }
    }
}
