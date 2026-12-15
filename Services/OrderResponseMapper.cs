using ARTISTO.Models;

namespace ARTISTO.Services;

internal static class OrderResponseMapper
{
    public static OrderResponse ToResponse(Order order)
    {
        return new OrderResponse
        {
            Id = order.Id,
            ArtworkListingId = order.ArtworkListingId,
            ArtworkTitle = order.ArtworkListing?.Title ?? string.Empty,
            ArtworkImageUrl = order.ArtworkListing?.ImageUrl,
            ArtworkCategory = order.ArtworkListing?.Category ?? ArtworkCategory.Other,
            Price = order.Price,
            BuyerId = order.BuyerId,
            BuyerDisplayName = order.Buyer?.DisplayName ?? string.Empty,
            BuyerCity = order.Buyer?.City ?? string.Empty,
            SellerId = order.SellerId,
            SellerDisplayName = order.Seller?.DisplayName ?? string.Empty,
            SellerCity = order.Seller?.City ?? string.Empty,
            Status = order.Status,
            PickupNotes = order.PickupNotes,
            CancellationReason = order.CancellationReason,
            CreatedAtUtc = order.CreatedAtUtc,
            HandedOverAtUtc = order.HandedOverAtUtc,
            CompletedAtUtc = order.CompletedAtUtc,
            CancelledAtUtc = order.CancelledAtUtc
        };
    }
}
