using Dapper;
using ModMove.Application.Common;
using ModMove.Application.Common.Exceptions;
using ModMove.Application.Common.Interfaces;
using ModMove.Application.Common.Interfaces.Persistence;
using ModMove.Application.Common.Messaging;
using ModMove.Domain.Entities;

namespace ModMove.Application.Features.Refunds.Queries.GetDriverInfoRequestDetail;

internal sealed class GetDriverInfoRequestDetailQueryHandler(
    ISqlConnectionFactory connectionFactory,
    ICurrentUserService currentUser,
    IFileStorage storage) : IQueryHandler<GetDriverInfoRequestDetailQuery, DriverInfoRequestDetailResponse>
{
    private const string Sql = """
        SELECT r.id AS RefundId,
               r.order_id AS OrderId,
               o.order_code AS OrderCode,
               o.order_status AS OrderStatus,
               r.source_type AS SourceType,
               r.refund_status AS RefundStatus,
               r.driver_info_request_note AS Question,
               (r.refund_status = 'Requested' AND r.driver_reply IS NULL) AS WaitingForYourReply,
               r.driver_reply AS DriverReply,
               r.driver_evidence_urls AS DriverEvidenceUrlsJson,
               pod.pickup_photo_urls AS PickupPhotoUrlsJson,
               pod.delivery_photo_url AS DeliveryPhotoUrl,
               r.created_at AS CreatedAt
        FROM refunds r
        JOIN shipping_orders o ON o.id = r.order_id
        LEFT JOIN proof_of_deliveries pod ON pod.order_id = o.id
        WHERE r.id = @RefundId
          AND r.driver_info_target_id = @DriverUserId
          AND r.driver_info_request_note IS NOT NULL
        """;

    public async Task<DriverInfoRequestDetailResponse> Handle(
        GetDriverInfoRequestDetailQuery request, CancellationToken cancellationToken)
    {
        var driverUserId = currentUser.RequireUserId();
        using var connection = connectionFactory.CreateConnection();
        await DriverAccess.LoadReadContextAsync(connection, driverUserId, cancellationToken);

        var row = await connection.QuerySingleOrDefaultAsync<Row>(
            new CommandDefinition(Sql, new { request.RefundId, DriverUserId = driverUserId }, cancellationToken: cancellationToken))
            ?? throw new NotFoundException(nameof(Refund), request.RefundId);

        return new DriverInfoRequestDetailResponse(
            row.RefundId,
            row.OrderId,
            row.OrderCode,
            row.OrderStatus,
            row.SourceType,
            row.RefundStatus,
            row.Question,
            row.WaitingForYourReply,
            row.DriverReply,
            SqlHelpers.ParseJsonList(row.DriverEvidenceUrlsJson).Select(storage.CreateViewUrl).ToList(),
            SqlHelpers.ParseJsonList(row.PickupPhotoUrlsJson).Select(storage.CreateViewUrl).ToList(),
            row.DeliveryPhotoUrl is null ? null : storage.CreateViewUrl(row.DeliveryPhotoUrl),
            SqlHelpers.ToUtc(row.CreatedAt));
    }

    private sealed class Row
    {
        public long RefundId { get; init; }
        public long OrderId { get; init; }
        public string OrderCode { get; init; } = "";
        public string OrderStatus { get; init; } = "";
        public string SourceType { get; init; } = "";
        public string RefundStatus { get; init; } = "";
        public string Question { get; init; } = "";
        public bool WaitingForYourReply { get; init; }
        public string? DriverReply { get; init; }
        public string? DriverEvidenceUrlsJson { get; init; }
        public string? PickupPhotoUrlsJson { get; init; }
        public string? DeliveryPhotoUrl { get; init; }
        public DateTime CreatedAt { get; init; }
    }
}
