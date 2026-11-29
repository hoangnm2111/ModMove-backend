using Dapper;
using ModMove.Application.Common;
using ModMove.Application.Common.Interfaces;
using ModMove.Application.Common.Interfaces.Persistence;
using ModMove.Application.Common.Messaging;
using ModMove.Application.Common.Models;

namespace ModMove.Application.Features.Refunds.Queries.GetDriverInfoRequests;

internal sealed class GetDriverInfoRequestsQueryHandler(
    ISqlConnectionFactory connectionFactory,
    ICurrentUserService currentUser) : IQueryHandler<GetDriverInfoRequestsQuery, PagedResult<DriverInfoRequestItemResponse>>
{
    private const string FromSql = """
        FROM refunds r
        JOIN shipping_orders o ON o.id = r.order_id
        WHERE r.driver_info_target_id = @DriverUserId
          AND r.driver_info_request_note IS NOT NULL
        """;

    private const string PageSql = $"""
        SELECT r.id AS RefundId,
               r.order_id AS OrderId,
               o.order_code AS OrderCode,
               r.source_type AS SourceType,
               r.refund_status AS RefundStatus,
               r.driver_info_request_note AS Question,
               (r.refund_status = 'Requested' AND r.driver_reply IS NULL) AS WaitingForYourReply,
               r.driver_reply AS DriverReply,
               r.created_at AS CreatedAt,
               COUNT(*) OVER() AS TotalCount
        {FromSql}
        ORDER BY (CASE WHEN r.refund_status = 'Requested' AND r.driver_reply IS NULL THEN 0 ELSE 1 END),
                 r.created_at DESC, r.id DESC
        LIMIT @PageSize OFFSET @Offset
        """;

    private const string CountSql = $"SELECT COUNT(*)\n{FromSql}";

    public async Task<PagedResult<DriverInfoRequestItemResponse>> Handle(
        GetDriverInfoRequestsQuery request, CancellationToken cancellationToken)
    {
        var driverUserId = currentUser.RequireUserId();
        using var connection = connectionFactory.CreateConnection();
        await DriverAccess.LoadReadContextAsync(connection, driverUserId, cancellationToken);

        var parameters = new
        {
            DriverUserId = driverUserId,
            request.PageSize,
            Offset = (request.Page - 1) * request.PageSize,
        };

        var rows = (await connection.QueryAsync<Row>(
            new CommandDefinition(PageSql, parameters, cancellationToken: cancellationToken))).AsList();

        var total = rows.Count > 0
            ? rows[0].TotalCount
            : request.Page > 1
                ? await connection.QueryFirstOrDefaultAsync<int>(
                    new CommandDefinition(CountSql, parameters, cancellationToken: cancellationToken))
                : 0;

        var items = rows.Select(r => new DriverInfoRequestItemResponse(
            r.RefundId,
            r.OrderId,
            r.OrderCode,
            r.SourceType,
            r.RefundStatus,
            r.Question,
            r.WaitingForYourReply,
            r.DriverReply,
            SqlHelpers.ToUtc(r.CreatedAt))).ToList();

        return new PagedResult<DriverInfoRequestItemResponse>(items, request.Page, request.PageSize, total);
    }

    private sealed class Row
    {
        public long RefundId { get; init; }
        public long OrderId { get; init; }
        public string OrderCode { get; init; } = "";
        public string SourceType { get; init; } = "";
        public string RefundStatus { get; init; } = "";
        public string Question { get; init; } = "";
        public bool WaitingForYourReply { get; init; }
        public string? DriverReply { get; init; }
        public DateTime CreatedAt { get; init; }
        public int TotalCount { get; init; }
    }
}
