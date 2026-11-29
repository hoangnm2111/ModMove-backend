using FluentValidation.TestHelper;
using ModMove.Application.Features.Incidents.Commands.CancelIncident;
using ModMove.Application.Features.Incidents.Commands.CancelOrderByIncident;
using ModMove.Application.Features.Incidents.Commands.ReassignIncidentDriver;
using ModMove.Application.Features.Incidents.Commands.ResolveIncidentContinue;
using ModMove.Application.Features.Incidents.Queries.GetReplacementDrivers;
using ModMove.Application.Features.Incidents.Queries.ListIncidents;
using ModMove.Application.Features.Monitoring.Queries.GetDispatcherOrderById;
using ModMove.Application.Features.Monitoring.Queries.ListDispatcherOrders;
using ModMove.Application.Features.Monitoring.Queries.ListHandledCases;
using ModMove.Application.Features.Refunds.Commands.ProposeComplaintResolution;
using ModMove.Application.Features.Refunds.Commands.ProposeIncidentRefundResolution;
using ModMove.Application.Features.Refunds.Commands.RequestComplaintDriverInfo;
using ModMove.Application.Features.Refunds.Commands.RequestComplaintInfo;
using ModMove.Application.Features.Refunds.Commands.RequestIncidentRefundDriverInfo;
using ModMove.Application.Features.Refunds.Commands.RequestIncidentRefundInfo;
using ModMove.Application.Features.Refunds.Queries.GetComplaintById;
using ModMove.Application.Features.Refunds.Queries.ListComplaints;
using ModMove.Domain.Enums;

namespace ModMove.UnitTests.Application;

public class DispatcherMonitoringValidatorTests
{
    private readonly ListDispatcherOrdersQueryValidator _ordersValidator = new();
    private readonly GetDispatcherOrderByIdQueryValidator _orderByIdValidator = new();
    private readonly ListHandledCasesQueryValidator _handledCasesValidator = new();

    [Fact]
    public void ListDispatcherOrders_valid_filter_parameters_pass_UTC001()
    {
        var query = new ListDispatcherOrdersQuery(OrderStatus.Pending, "MM2026", null, null, 1, 20);
        _ordersValidator.TestValidate(query).ShouldNotHaveAnyValidationErrors();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(10_001)]
    public void ListDispatcherOrders_page_outside_bounds_is_rejected_UTC002(int page)
    {
        var query = new ListDispatcherOrdersQuery(Page: page, PageSize: 20);
        _ordersValidator.TestValidate(query).ShouldHaveValidationErrorFor(x => x.Page);
    }

    [Fact]
    public void ListDispatcherOrders_page_size_below_minimum_is_rejected_UTC003()
    {
        var query = new ListDispatcherOrdersQuery(Page: 1, PageSize: 0);
        _ordersValidator.TestValidate(query).ShouldHaveValidationErrorFor(x => x.PageSize);
    }

    [Fact]
    public void ListDispatcherOrders_page_size_above_maximum_is_rejected_UTC004()
    {
        var query = new ListDispatcherOrdersQuery(Page: 1, PageSize: 51);
        _ordersValidator.TestValidate(query).ShouldHaveValidationErrorFor(x => x.PageSize);
    }

    [Fact]
    public void ListDispatcherOrders_inverted_date_range_is_rejected_UTC005()
    {
        var from = new DateTimeOffset(2026, 11, 10, 0, 0, 0, TimeSpan.Zero);
        var to = new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero);
        var query = new ListDispatcherOrdersQuery(From: from, To: to);
        _ordersValidator.TestValidate(query).ShouldHaveValidationErrorFor(x => x.To);
    }

    [Fact]
    public void ListDispatcherOrders_valid_date_range_passes_UTC006()
    {
        var from = new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero);
        var to = new DateTimeOffset(2026, 11, 10, 0, 0, 0, TimeSpan.Zero);
        var query = new ListDispatcherOrdersQuery(From: from, To: to);
        _ordersValidator.TestValidate(query).ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public void ListDispatcherOrders_search_keyword_at_100_character_limit_passes_UTC007()
    {
        var query = new ListDispatcherOrdersQuery(Search: new string('A', 100));
        _ordersValidator.TestValidate(query).ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public void ListDispatcherOrders_search_keyword_over_100_characters_is_rejected_UTC008()
    {
        var query = new ListDispatcherOrdersQuery(Search: new string('A', 101));
        _ordersValidator.TestValidate(query).ShouldHaveValidationErrorFor(x => x.Search);
    }

    [Fact]
    public void GetDispatcherOrderById_valid_positive_id_passes_UTC009()
    {
        _orderByIdValidator.TestValidate(new GetDispatcherOrderByIdQuery(15)).ShouldNotHaveAnyValidationErrors();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void GetDispatcherOrderById_zero_or_negative_id_is_rejected_UTC010(long orderId)
    {
        _orderByIdValidator.TestValidate(new GetDispatcherOrderByIdQuery(orderId)).ShouldHaveValidationErrorFor(x => x.Id);
    }

    [Fact]
    public void ListHandledCases_valid_query_passes_UTC011()
    {
        var query = new ListHandledCasesQuery(HandledCaseType.Incident, 1, 20);
        _handledCasesValidator.TestValidate(query).ShouldNotHaveAnyValidationErrors();
    }

    [Theory]
    [InlineData(0, 20)]
    [InlineData(1, 0)]
    [InlineData(1, 51)]
    public void ListHandledCases_out_of_range_paging_is_rejected_UTC012(int page, int pageSize)
    {
        var query = new ListHandledCasesQuery(HandledCaseType.Incident, page, pageSize);
        _handledCasesValidator.TestValidate(query).ShouldHaveAnyValidationError();
    }
}

public class DispatcherIncidentValidatorTests
{
    private readonly ResolveIncidentContinueCommandValidator _continueValidator = new();
    private readonly ReassignIncidentDriverCommandValidator _reassignValidator = new();
    private readonly CancelOrderByIncidentCommandValidator _cancelOrderValidator = new();
    private readonly CancelIncidentCommandValidator _cancelIncidentValidator = new();
    private readonly GetReplacementDriversQueryValidator _replacementValidator = new();
    private readonly ListIncidentsQueryValidator _listIncidentsValidator = new();

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void ResolveIncidentContinue_empty_reason_is_rejected_UTC025(string reason)
    {
        _continueValidator.TestValidate(new ResolveIncidentContinueCommand(1, reason))
            .ShouldHaveValidationErrorFor(x => x.Reason);
    }

    [Fact]
    public void ResolveIncidentContinue_reason_within_limit_passes_UTC026()
    {
        _continueValidator.TestValidate(new ResolveIncidentContinueCommand(1, new string('a', 500)))
            .ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public void ResolveIncidentContinue_reason_over_limit_is_rejected_UTC027()
    {
        _continueValidator.TestValidate(new ResolveIncidentContinueCommand(1, new string('a', 1001)))
            .ShouldHaveValidationErrorFor(x => x.Reason);
    }

    [Theory]
    [InlineData(0, 12)]
    [InlineData(1, 0)]
    [InlineData(1, -5)]
    public void ReassignIncidentDriver_invalid_ids_are_rejected_UTC028(long incidentId, long newDriverId)
    {
        _reassignValidator.TestValidate(new ReassignIncidentDriverCommand(incidentId, newDriverId, "Đổi xe"))
            .ShouldHaveAnyValidationError();
    }

    [Fact]
    public void ReassignIncidentDriver_valid_command_passes_UTC029()
    {
        _reassignValidator.TestValidate(new ReassignIncidentDriverCommand(1, 12, "Xe cứu hộ tiếp nhận"))
            .ShouldNotHaveAnyValidationErrors();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void CancelOrderByIncident_empty_reason_is_rejected_UTC030(string reason)
    {
        _cancelOrderValidator.TestValidate(new CancelOrderByIncidentCommand(1, reason, true))
            .ShouldHaveValidationErrorFor(x => x.Reason);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void CancelIncident_empty_reason_is_rejected_UTC031(string reason)
    {
        _cancelIncidentValidator.TestValidate(new CancelIncidentCommand(1, reason))
            .ShouldHaveValidationErrorFor(x => x.Reason);
    }

    [Fact]
    public void GetReplacementDrivers_and_ListIncidents_validators_enforce_bounds_UTC032()
    {
        _replacementValidator.TestValidate(new GetReplacementDriversQuery(1)).ShouldNotHaveAnyValidationErrors();
        _replacementValidator.TestValidate(new GetReplacementDriversQuery(0)).ShouldHaveValidationErrorFor(x => x.IncidentId);

        _listIncidentsValidator.TestValidate(new ListIncidentsQuery(IncidentResolutionStatus.Open, IncidentType.VehicleBreakdown, "MM2026", 1, 20))
            .ShouldNotHaveAnyValidationErrors();
        _listIncidentsValidator.TestValidate(new ListIncidentsQuery(null, null, null, 1, 101))
            .ShouldHaveValidationErrorFor(x => x.PageSize);
    }
}

public class DispatcherComplaintValidatorTests
{
    private readonly RequestComplaintInfoCommandValidator _requestComplaintInfoValidator = new();
    private readonly ProposeComplaintResolutionCommandValidator _proposeComplaintValidator = new();
    private readonly RequestIncidentRefundInfoCommandValidator _requestIncidentInfoValidator = new();
    private readonly ProposeIncidentRefundResolutionCommandValidator _proposeIncidentValidator = new();
    private readonly ListComplaintsQueryValidator _listComplaintsValidator = new();
    private readonly GetComplaintByIdQueryValidator _getComplaintByIdValidator = new();

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void RequestComplaintInfo_empty_note_is_rejected_UTC042(string note)
    {
        _requestComplaintInfoValidator.TestValidate(new RequestComplaintInfoCommand(1, note))
            .ShouldHaveValidationErrorFor(x => x.Note);
    }

    [Fact]
    public void RequestComplaintInfo_note_exceeding_maximum_length_is_rejected_UTC043()
    {
        _requestComplaintInfoValidator.TestValidate(new RequestComplaintInfoCommand(1, new string('n', 1001)))
            .ShouldHaveValidationErrorFor(x => x.Note);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(50_000.5)]
    public void ProposeComplaintResolution_negative_or_fractional_amount_is_rejected_UTC044(decimal amount)
    {
        _proposeComplaintValidator.TestValidate(new ProposeComplaintResolutionCommand(1, amount, "Lý do"))
            .ShouldHaveValidationErrorFor(x => x.Amount);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void ProposeComplaintResolution_empty_reason_is_rejected_UTC045(string reason)
    {
        _proposeComplaintValidator.TestValidate(new ProposeComplaintResolutionCommand(1, 50_000m, reason))
            .ShouldHaveValidationErrorFor(x => x.Reason);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void RequestIncidentRefundInfo_empty_note_is_rejected_UTC046(string note)
    {
        _requestIncidentInfoValidator.TestValidate(new RequestIncidentRefundInfoCommand(1, note))
            .ShouldHaveValidationErrorFor(x => x.Note);
    }

    [Fact]
    public void ProposeIncidentRefundResolution_valid_command_passes_UTC047()
    {
        _proposeIncidentValidator.TestValidate(new ProposeIncidentRefundResolutionCommand(1, 80_000m, "Đền bù 1 phần"))
            .ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public void ListComplaints_and_GetComplaintById_validators_enforce_bounds_UTC048()
    {
        _listComplaintsValidator.TestValidate(new ListComplaintsQuery(ComplaintStage.NeedsReview, "MM2026", 1, 20))
            .ShouldNotHaveAnyValidationErrors();
        _listComplaintsValidator.TestValidate(new ListComplaintsQuery(null, null, 1, 101))
            .ShouldHaveValidationErrorFor(x => x.PageSize);

        _getComplaintByIdValidator.TestValidate(new GetComplaintByIdQuery(10)).ShouldNotHaveAnyValidationErrors();
        _getComplaintByIdValidator.TestValidate(new GetComplaintByIdQuery(0)).ShouldHaveValidationErrorFor(x => x.Id);
    }

    [Fact]
    public void RequestComplaintDriverInfo_and_RequestIncidentRefundDriverInfo_validators_enforce_id_and_note_bounds_GB43()
    {
        var complaintDriverValidator = new RequestComplaintDriverInfoCommandValidator();
        complaintDriverValidator.TestValidate(new RequestComplaintDriverInfoCommand(1, "Vui lòng giải trình"))
            .ShouldNotHaveAnyValidationErrors();
        complaintDriverValidator.TestValidate(new RequestComplaintDriverInfoCommand(0, "Vui lòng giải trình"))
            .ShouldHaveValidationErrorFor(x => x.ComplaintId);
        complaintDriverValidator.TestValidate(new RequestComplaintDriverInfoCommand(1, "   "))
            .ShouldHaveValidationErrorFor(x => x.Note);
        complaintDriverValidator.TestValidate(new RequestComplaintDriverInfoCommand(1, new string('x', 1001)))
            .ShouldHaveValidationErrorFor(x => x.Note);

        var incidentDriverValidator = new RequestIncidentRefundDriverInfoCommandValidator();
        incidentDriverValidator.TestValidate(new RequestIncidentRefundDriverInfoCommand(1, "Vui lòng gửi ảnh đối chứng"))
            .ShouldNotHaveAnyValidationErrors();
        incidentDriverValidator.TestValidate(new RequestIncidentRefundDriverInfoCommand(-1, "Vui lòng gửi ảnh đối chứng"))
            .ShouldHaveValidationErrorFor(x => x.IncidentId);
        incidentDriverValidator.TestValidate(new RequestIncidentRefundDriverInfoCommand(1, ""))
            .ShouldHaveValidationErrorFor(x => x.Note);
        incidentDriverValidator.TestValidate(new RequestIncidentRefundDriverInfoCommand(1, new string('x', 1001)))
            .ShouldHaveValidationErrorFor(x => x.Note);
    }
}
