using ARTISTO.Data;
using ARTISTO.Models;
using Microsoft.EntityFrameworkCore;

namespace ARTISTO.Services;

public sealed class OfferNegotiationService(
    IOfferRepository offers,
    IOrderPlacementService orders,
    INotificationService notifications,
    ArtistoDbContext db,
    ArtistoMetrics metrics) : IOfferNegotiationService
{
    public async Task<ServiceResult<OfferResponse>> AcceptOfferAsync(int id, int userId)
    {
        var offer = await offers.GetByIdForUpdateAsync(id);
        if (offer is null)
        {
            return ServiceResult<OfferResponse>.NotFound($"Offer {id} was not found.");
        }

        var sellerId = offer.ArtworkListing?.UserId;
        decimal agreedPrice;

        if (offer.Status == OfferStatus.Pending)
        {
            if (sellerId != userId)
            {
                return ServiceResult<OfferResponse>.Forbidden("Only the seller can accept this offer.");
            }

            agreedPrice = offer.Amount;
        }
        else if (offer.Status == OfferStatus.Countered)
        {
            if (offer.BuyerId != userId)
            {
                return ServiceResult<OfferResponse>.Forbidden("Only the buyer can accept the counter-offer.");
            }

            agreedPrice = offer.CounterAmount!.Value;
        }
        else
        {
            return ServiceResult<OfferResponse>.BadRequest(
                $"This offer is already {offer.Status.ToString().ToLowerInvariant()}.");
        }

        // Save the order, offer changes and notifications in one transaction.
        await using var transaction = await db.Database.BeginTransactionAsync();
        await db.LockListingAsync(offer.ArtworkListingId);

        offer.Status = OfferStatus.Accepted;
        offer.RespondedAtUtc = DateTime.UtcNow;

        var otherOffers = await offers.GetOpenOffersForListingAsync(offer.ArtworkListingId, offer.Id);
        foreach (var other in otherOffers)
        {
            other.Status = OfferStatus.Declined;
            other.RespondedAtUtc = DateTime.UtcNow;
        }

        var orderResult = await orders.CreateOrderFromOfferAsync(offer.ArtworkListingId, offer.BuyerId, agreedPrice);
        if (!orderResult.IsSuccess)
        {
            return new ServiceResult<OfferResponse>(default, orderResult.Status, orderResult.ErrorMessage);
        }

        offer.OrderId = orderResult.Value!.Id;

        // Offers submitted after otherOffers was loaded are declined now that the artwork is reserved.
        var lateBuyerIds = await offers.DeclineOpenOffersIfListingUnavailableAsync(offer.ArtworkListingId, offer.Id);

        var otherPartyId = userId == offer.BuyerId ? sellerId : offer.BuyerId;
        if (otherPartyId is int notifyUserId)
        {
            await notifications.NotifyAsync(
                notifyUserId,
                NotificationType.OfferAccepted,
                $"The offer for \"{offer.ArtworkListing?.Title}\" was accepted. An order for {agreedPrice} EUR was created.",
                $"/orders/{offer.OrderId}");
        }

        var declinedBuyerIds = otherOffers
            .Select(other => other.BuyerId)
            .Concat(lateBuyerIds)
            .Distinct();

        foreach (var declinedBuyerId in declinedBuyerIds)
        {
            await notifications.NotifyAsync(
                declinedBuyerId,
                NotificationType.OfferDeclined,
                $"Your offer for \"{offer.ArtworkListing?.Title}\" was declined because the artwork was sold to another buyer.",
                "/offers");
        }

        if (!await TrySaveAsync())
        {
            return ServiceResult<OfferResponse>.Conflict(OfferChangedMessage);
        }

        await transaction.CommitAsync();
        metrics.RecordOrderPlaced();

        return ServiceResult<OfferResponse>.Success(OfferResponseMapper.ToResponse(offer));
    }

    public async Task<ServiceResult<OfferResponse>> DeclineOfferAsync(int id, int userId)
    {
        var offer = await offers.GetByIdForUpdateAsync(id);
        if (offer is null)
        {
            return ServiceResult<OfferResponse>.NotFound($"Offer {id} was not found.");
        }

        var sellerId = offer.ArtworkListing?.UserId;

        if (offer.Status == OfferStatus.Pending)
        {
            if (sellerId != userId)
            {
                return ServiceResult<OfferResponse>.Forbidden("Only the seller can decline this offer.");
            }
        }
        else if (offer.Status == OfferStatus.Countered)
        {
            if (offer.BuyerId != userId)
            {
                return ServiceResult<OfferResponse>.Forbidden("Only the buyer can decline the counter-offer.");
            }
        }
        else
        {
            return ServiceResult<OfferResponse>.BadRequest(
                $"This offer is already {offer.Status.ToString().ToLowerInvariant()}.");
        }

        offer.Status = OfferStatus.Declined;
        offer.RespondedAtUtc = DateTime.UtcNow;

        var otherPartyId = userId == offer.BuyerId ? sellerId : offer.BuyerId;
        if (otherPartyId is int notifyUserId)
        {
            await notifications.NotifyAsync(
                notifyUserId,
                NotificationType.OfferDeclined,
                $"The offer for \"{offer.ArtworkListing?.Title}\" was declined.",
                "/offers");
        }

        if (!await TrySaveAsync())
        {
            return ServiceResult<OfferResponse>.Conflict(OfferChangedMessage);
        }

        return ServiceResult<OfferResponse>.Success(OfferResponseMapper.ToResponse(offer));
    }

    public async Task<ServiceResult<OfferResponse>> CounterOfferAsync(int id, CounterOfferRequest request, int userId)
    {
        var offer = await offers.GetByIdForUpdateAsync(id);
        if (offer is null)
        {
            return ServiceResult<OfferResponse>.NotFound($"Offer {id} was not found.");
        }

        var listing = offer.ArtworkListing;
        if (listing is null || listing.UserId != userId)
        {
            return ServiceResult<OfferResponse>.Forbidden("Only the seller can make a counter-offer.");
        }

        if (offer.Status != OfferStatus.Pending)
        {
            return ServiceResult<OfferResponse>.BadRequest("Only pending offers can be countered.");
        }

        if (!listing.IsAvailable)
        {
            return ServiceResult<OfferResponse>.Conflict("This artwork is no longer available.");
        }

        if (decimal.Round(request.Amount, 2) != request.Amount)
        {
            return ServiceResult<OfferResponse>.BadRequest("The counter-offer amount can have at most two decimal places.");
        }

        if (request.Amount <= offer.Amount)
        {
            return ServiceResult<OfferResponse>.BadRequest("The counter-offer must be higher than the buyer's offer.");
        }

        if (request.Amount > listing.Price)
        {
            return ServiceResult<OfferResponse>.BadRequest("The counter-offer cannot be higher than the listing price.");
        }

        offer.Status = OfferStatus.Countered;
        offer.CounterAmount = request.Amount;
        offer.CounterMessage = string.IsNullOrWhiteSpace(request.Message) ? null : request.Message.Trim();
        offer.RespondedAtUtc = DateTime.UtcNow;

        await notifications.NotifyAsync(
            offer.BuyerId,
            NotificationType.OfferCountered,
            $"The seller countered your offer for \"{listing.Title}\" with {request.Amount} EUR.",
            "/offers");

        if (!await TrySaveAsync())
        {
            return ServiceResult<OfferResponse>.Conflict(OfferChangedMessage);
        }

        return ServiceResult<OfferResponse>.Success(OfferResponseMapper.ToResponse(offer));
    }

    private const string OfferChangedMessage =
        "This offer was changed by someone else at the same time. Refresh it and try again.";

    // Returns false when another request changed the same offer first.
    private async Task<bool> TrySaveAsync()
    {
        try
        {
            await offers.SaveChangesAsync();
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            return false;
        }
    }
}
