using FluentValidation.TestHelper;
using ModMove.Application.Common.Exceptions;
using ModMove.Application.Common.Interfaces.Persistence;
using ModMove.Application.Features.Incidents;
using ModMove.Application.Features.Incidents.Commands.ReleaseIncident;
using ModMove.Application.Features.Incidents.Commands.ReportIncidentByDispatcher;
using ModMove.Application.Features.Incidents.Commands.StartIncidentHandling;
using ModMove.Domain.Entities;
using ModMove.Domain.Enums;

namespace ModMove.UnitTests.Application;

public class IncidentHandlingRulesTests
{
    [Fact]
    public void EnsureCanHandle_allows_open_incident_for_any_dispatcher()
    {
        var incident = InTransitIncident.Report(10L, 20L, IncidentType.VehicleBreakdown, "Xe hỏng", null, null, null);

        var ex = Record.Exception(() => IncidentHandlingRules.EnsureCanHandle(incident, dispatcherId: 99L));

        Assert.Null(ex);
    }

    [Fact]
    public void EnsureCanHandle_allows_in_progress_incident_for_same_dispatcher()
    {
        var incident = InTransitIncident.Report(10L, 20L, IncidentType.VehicleBreakdown, "Xe hỏng", null, null, null);
        incident.StartHandling(dispatcherId: 99L);

        var ex = Record.Exception(() => IncidentHandlingRules.EnsureCanHandle(incident, dispatcherId: 99L));

        Assert.Null(ex);
    }

    [Fact]
    public void EnsureCanHandle_throws_conflict_when_another_dispatcher_is_handling_Q7()
    {
        var incident = InTransitIncident.Report(10L, 20L, IncidentType.VehicleBreakdown, "Xe hỏng", null, null, null);
        incident.StartHandling(dispatcherId: 99L);

        Assert.Throws<ConflictException>(() => IncidentHandlingRules.EnsureCanHandle(incident, dispatcherId: 100L));
    }

    [Fact]
    public void ReferencePoint_uses_incident_coordinates_when_both_are_present()
    {
        var point = IncidentHandlingRules.ReferencePoint(21.0500m, 105.8100m, 21.0285m, 105.8542m);

        Assert.Equal((21.0500m, 105.8100m), point);
    }

    [Theory]
    [InlineData(21.0500, null)]
    [InlineData(null, 105.8100)]
    [InlineData(null, null)]
    public void ReferencePoint_falls_back_to_pickup_when_either_coordinate_is_missing(double? lat, double? lon)
    {
        var point = IncidentHandlingRules.ReferencePoint(
            lat is { } la ? (decimal)la : null,
            lon is { } lo ? (decimal)lo : null,
            21.0285m,
            105.8542m);

        Assert.Equal((21.0285m, 105.8542m), point);
    }

    [Fact]
    public void ReportIncidentByDispatcher_valid_command_passes()
    {
        var validator = new ReportIncidentByDispatcherCommandValidator();
        var cmd = new ReportIncidentByDispatcherCommand(10L, IncidentType.Other, "Tài xế không liên lạc được");

        validator.TestValidate(cmd).ShouldNotHaveAnyValidationErrors();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void ReportIncidentByDispatcher_invalid_order_id_fails(long orderId)
    {
        var validator = new ReportIncidentByDispatcherCommandValidator();
        var cmd = new ReportIncidentByDispatcherCommand(orderId, IncidentType.Other, "Mô tả sự cố");

        validator.TestValidate(cmd).ShouldHaveValidationErrorFor(x => x.OrderId);
    }

    [Fact]
    public void ReportIncidentByDispatcher_empty_or_too_long_description_fails()
    {
        var validator = new ReportIncidentByDispatcherCommandValidator();

        validator.TestValidate(new ReportIncidentByDispatcherCommand(10L, IncidentType.Other, ""))
            .ShouldHaveValidationErrorFor(x => x.Description);
        validator.TestValidate(new ReportIncidentByDispatcherCommand(10L, IncidentType.Other, new string('x', 1001)))
            .ShouldHaveValidationErrorFor(x => x.Description);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void StartIncidentHandling_and_ReleaseIncident_reject_non_positive_ids(long incidentId)
    {
        var startValidator = new StartIncidentHandlingCommandValidator();
        var releaseValidator = new ReleaseIncidentCommandValidator();

        startValidator.TestValidate(new StartIncidentHandlingCommand(incidentId))
            .ShouldHaveValidationErrorFor(x => x.IncidentId);
        releaseValidator.TestValidate(new ReleaseIncidentCommand(incidentId))
            .ShouldHaveValidationErrorFor(x => x.IncidentId);
    }

    [Fact]
    public void StartIncidentHandling_and_ReleaseIncident_accept_positive_ids()
    {
        var startValidator = new StartIncidentHandlingCommandValidator();
        var releaseValidator = new ReleaseIncidentCommandValidator();

        startValidator.TestValidate(new StartIncidentHandlingCommand(42L)).ShouldNotHaveAnyValidationErrors();
        releaseValidator.TestValidate(new ReleaseIncidentCommand(42L)).ShouldNotHaveAnyValidationErrors();
    }

    [Theory]
    [InlineData(UserRole.Driver, true)]
    [InlineData(UserRole.Customer, false)]
    [InlineData(UserRole.Dispatcher, false)]
    [InlineData(UserRole.Administrator, false)]
    public async Task ReportedByDriverAsync_returns_true_only_for_driver_role(UserRole role, bool expected)
    {
        var reporter = User.Create("Người báo", "0900000099", "rep@x.vn", "h:x", role, emailVerified: true);
        typeof(ModMove.Domain.Common.BaseEntity).GetProperty("Id")!.SetValue(reporter, 55L);
        var users = new StubUsers(reporter);
        var incident = InTransitIncident.Report(10L, 55L, IncidentType.Other, "Sự cố", null, null, null);

        var actual = await IncidentHandlingRules.ReportedByDriverAsync(incident, users, CancellationToken.None);

        Assert.Equal(expected, actual);
    }

    [Fact]
    public async Task ReportedByDriverAsync_returns_false_when_reporter_is_missing()
    {
        var users = new StubUsers();
        var incident = InTransitIncident.Report(10L, 999L, IncidentType.Other, "Sự cố", null, null, null);

        Assert.False(await IncidentHandlingRules.ReportedByDriverAsync(incident, users, CancellationToken.None));
    }

    [Fact]
    public void Entity_ReferencePoint_uses_incident_coordinates_for_driver_report_and_driver_gps_for_customer_report_7_2()
    {
        var now = new DateTimeOffset(2026, 11, 20, 8, 0, 0, TimeSpan.Zero);
        var order = ShippingOrder.Create(
            "MM20261120001", customerId: 1L, vehicleTypeId: 1L, couponId: null,
            "Điểm lấy", 10.7700m, 106.7000m, "Điểm giao", 10.8500m, 106.7800m,
            "Người Nhận", "0911222333", 10m, 25, false, 180_000m, 0m, 0m,
            PaymentMethod.Cash, PayerRole.Sender,
            CargoDetail.Create("FURNITURE", 1, 50m, 100, 50, 50, ["a.jpg"], null), now);

        var driverProfile = DriverProfile.Create(userId: 4L, "f.jpg", "b.jpg");
        driverProfile.UpdateLocation(10.8123m, 106.7456m, now);

        var incidentWithCoords = InTransitIncident.Report(
            order.Id, 4L, IncidentType.VehicleBreakdown, "Xe hỏng", null, 10.7999m, 106.7222m);

        // Driver-reported: uses incident coordinates where the vehicle broke down
        var fromDriverReport = IncidentHandlingRules.ReferencePoint(
            incidentWithCoords, reportedByDriver: true, order, driverProfile);
        Assert.Equal((10.7999m, 106.7222m), fromDriverReport);

        // Customer/Dispatcher-reported: ignores customer phone coordinates and uses current driver's last GPS
        var fromCustomerReport = IncidentHandlingRules.ReferencePoint(
            incidentWithCoords, reportedByDriver: false, order, driverProfile);
        Assert.Equal((10.8123m, 106.7456m), fromCustomerReport);

        // Fallback to order pickup when current driver has no GPS or is null
        var fromMissingDriver = IncidentHandlingRules.ReferencePoint(
            incidentWithCoords, reportedByDriver: false, order, currentDriver: null);
        Assert.Equal((10.7700m, 106.7000m), fromMissingDriver);
    }

    private sealed class StubUsers(params User[] seed) : IUserRepository
    {
        private readonly Dictionary<long, User> _byId = seed.ToDictionary(u => u.Id);

        public Task<User?> GetByIdAsync(long id, CancellationToken cancellationToken = default) =>
            Task.FromResult(_byId.GetValueOrDefault(id));

        public Task<User?> GetByEmailAsync(string email, CancellationToken cancellationToken = default) =>
            Task.FromResult(_byId.Values.FirstOrDefault(u => u.Email == email));

        public Task<bool> IsEmailOrPhoneTakenAsync(string email, string phoneNumber, CancellationToken cancellationToken = default) =>
            Task.FromResult(false);

        public Task<bool> IsPhoneTakenByAnotherAsync(string phoneNumber, long userId, CancellationToken cancellationToken = default) =>
            Task.FromResult(false);

        public Task ReleaseFcmTokenAsync(string token, long keepForUserId, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public void Add(User aggregate) => _byId[aggregate.Id] = aggregate;
        public void Update(User aggregate) { }
        public void Remove(User aggregate) => _byId.Remove(aggregate.Id);
    }
}
