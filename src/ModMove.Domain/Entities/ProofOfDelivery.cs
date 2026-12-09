using ModMove.Domain.Common;
using ModMove.Domain.Enums;

namespace ModMove.Domain.Entities;

/// <summary>Cargo evidence at pickup and handover evidence at drop-off (one per order).</summary>
public sealed class ProofOfDelivery : BaseAuditableEntity
{
    private ProofOfDelivery() { }

    public long OrderId { get; private set; }

    /// <summary>The 2 to 5 photos the driver took at pickup (GB-11, DECISIONS 6.3): evidence for a later complaint or incident.</summary>
    public List<string>? PickupPhotoUrls { get; private set; }

    /// <summary>Old orders only (before 2026-12-09): how often pickup photos were sent for the customer's review. No longer written.</summary>
    public int PickupSubmissionCount { get; private set; }

    /// <summary>Verified for every new order, since nobody reviews the photos; old orders may still say Pending or Rejected.</summary>
    public ProofStatus ProofStatus { get; private set; } = ProofStatus.Pending;

    /// <summary>Old orders only: the customer's reason when they rejected the photos. No longer written.</summary>
    public string? RejectionReason { get; private set; }

    public string? DeliveryPhotoUrl { get; private set; }
    public DateTimeOffset? DeliveryCompletionTime { get; private set; }

    internal static ProofOfDelivery Create() => new();

    internal void RecordPickup(IEnumerable<string> photoUrls)
    {
        PickupPhotoUrls = [.. photoUrls];
        ProofStatus = ProofStatus.Verified;
    }

    internal void RecordDelivery(string photoUrl, DateTimeOffset at)
    {
        DeliveryPhotoUrl = photoUrl;
        DeliveryCompletionTime = at;
    }
}
