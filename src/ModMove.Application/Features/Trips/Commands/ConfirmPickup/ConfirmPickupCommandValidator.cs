using FluentValidation;
using ModMove.Application.Common.Interfaces;

namespace ModMove.Application.Features.Trips.Commands.ConfirmPickup;

internal sealed class ConfirmPickupCommandValidator : AbstractValidator<ConfirmPickupCommand>
{
    public ConfirmPickupCommandValidator(IFileStorage storage)
    {
        RuleFor(x => x.OrderId).GreaterThan(0);
        // The 2 to 5 count is checked by ShippingOrder.ConfirmPickup, so the client gets PICKUP_PHOTOS_REQUIRED or TOO_MANY_PHOTOS (DECISIONS 6.3, MSG44/MSG03).
        RuleFor(x => x.PhotoUrls)
            .NotNull()
            .Must(urls => urls is null || urls.All(u => !string.IsNullOrWhiteSpace(u) && storage.IsOwnedUrl(u)))
            .WithMessage("Upload the photos through POST api/driver/uploads first.");
    }
}

