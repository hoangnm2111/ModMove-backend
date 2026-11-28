using FluentValidation.TestHelper;
using ModMove.Application.Common.Exceptions;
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
}
