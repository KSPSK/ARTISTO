using ARTISTO.Models;

namespace ARTISTO.Services;

internal static class OfferResponseMapper
{
    public static OfferResponse ToResponse(Offer offer)
    {
        return new OfferResponse
        {
            Id = offer.Id,
            ArtworkListingId = offer.ArtworkListingId,
            ArtworkTitle = offer.ArtworkListing?.Title ?? string.Empty,
            ArtworkImageUrl = offer.ArtworkListing?.ImageUrl,
            ListingPrice = offer.ArtworkListing?.Price ?? 0,
            BuyerId = offer.BuyerId,
            BuyerDisplayName = offer.Buyer?.DisplayName ?? string.Empty,
            SellerId = offer.ArtworkListing?.UserId,
            SellerDisplayName = offer.ArtworkListing?.User?.DisplayName ?? string.Empty,
            Amount = offer.Amount,
            Message = offer.Message,
            Status = offer.Status,
            CounterAmount = offer.CounterAmount,
            CounterMessage = offer.CounterMessage,
            OrderId = offer.OrderId,
            CreatedAtUtc = offer.CreatedAtUtc,
            RespondedAtUtc = offer.RespondedAtUtc
        };
    }
}
