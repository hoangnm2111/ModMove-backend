using ModMove.Domain.Common;
using ModMove.Domain.Exceptions;

namespace ModMove.Domain.Entities;

/// <summary>Discount code loaded as seed data (GB-21).</summary>
public sealed class Coupon : BaseAuditableEntity, IAggregateRoot
{
    private Coupon() { }

    public string DiscountCode { get; private set; } = null!;

    /// <summary>VND off the order total.</summary>
    public decimal DiscountValue { get; private set; }

    public decimal MinimumOrderValue { get; private set; }
    public DateTimeOffset ValidFrom { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }

    /// <summary>Null = unlimited.</summary>
    public int? UsageLimit { get; private set; }

    public int UsedCount { get; private set; }
    public bool IsActive { get; private set; } = true;

    public static Coupon Create(
        string discountCode, decimal discountValue, decimal minimumOrderValue,
        DateTimeOffset validFrom, DateTimeOffset expiresAt, int? usageLimit) =>
        new()
        {
            DiscountCode = discountCode,
            DiscountValue = discountValue,
            MinimumOrderValue = minimumOrderValue,
            ValidFrom = validFrom,
            ExpiresAt = expiresAt,
            UsageLimit = usageLimit,
        };

    /// <summary>GB-21: minimum spend, valid dates and unused limit must all hold.</summary>
    public void EnsureApplicable(decimal orderValue, DateTimeOffset now)
    {
        if (!IsActive)
            throw new DomainException("The coupon is not valid at this time.", "COUPON_INACTIVE");
        if (now < ValidFrom || now > ExpiresAt)
            throw new DomainException("The coupon is not valid at this time.", "COUPON_EXPIRED");
        if (UsageLimit is not null && UsedCount >= UsageLimit)
            throw new DomainException("The coupon has reached its usage limit.", "COUPON_LIMIT_REACHED");
        if (orderValue < MinimumOrderValue)
            throw new DomainException("The order does not reach the minimum value of the coupon.", "COUPON_MIN_ORDER_NOT_MET");
    }

    /// <summary>Discount for an order value; never more than the order itself.</summary>
    public decimal DiscountFor(decimal orderValue) => Math.Min(DiscountValue, orderValue);

    /// <summary>
    /// SRS III.4.7: the Admin edits the terms of a coupon. The code itself never changes, because orders already placed point
    /// to it and keep the discount fixed at booking (DECISIONS 4.4). The usage limit cannot drop below the uses so far.
    /// </summary>
    public void UpdateTerms(
        decimal discountValue, decimal minimumOrderValue, DateTimeOffset validFrom, DateTimeOffset expiresAt, int? usageLimit)
    {
        if (usageLimit is not null && usageLimit < UsedCount)
            throw new DomainException(
                $"The usage limit cannot be lower than the {UsedCount} uses so far.", "COUPON_LIMIT_BELOW_USED");

        DiscountValue = discountValue;
        MinimumOrderValue = minimumOrderValue;
        ValidFrom = validFrom;
        ExpiresAt = expiresAt;
        UsageLimit = usageLimit;
    }

    public void MarkUsed() => UsedCount++;

    public void SetActive(bool isActive) => IsActive = isActive;
}
