using ARTISTO.Data;
using ARTISTO.Models;

namespace ARTISTO.Services;

public sealed class OfferCreationService(
    IOfferRepository offers,
    INotificationService notifications,
    ArtistoDbContext db) : IOfferCreationService
{
    public async Task<ServiceResult<OfferResponse>> CreateOfferAsync(
        CreateOfferRequest request, int buyerId, CancellationToken cancellationToken)
    {
        if (decimal.Round(request.Amount, 2) != request.Amount)
        {
            return ServiceResult<OfferResponse>.BadRequest("The offer amount can have at most two decimal places.");
        }

        var eligibilityError = await GetEligibilityErrorAsync(request.ArtworkListingId, buyerId, cancellationToken);
        if (eligibilityError is not null)
        {
            return eligibilityError;
        }

        var offer = new Offer
        {
            ArtworkListingId = request.ArtworkListingId,
            BuyerId = buyerId,
            Amount = request.Amount,
            Message = string.IsNullOrWhiteSpace(request.Message) ? null : request.Message.Trim()
        };

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.LockListingAsync(request.ArtworkListingId, cancellationToken);

        var id = await offers.TryInsertAsync(offer, cancellationToken);
        if (id is null)
        {
            return await GetEligibilityErrorAsync(request.ArtworkListingId, buyerId, cancellationToken)
                ?? ServiceResult<OfferResponse>.Conflict("You already have a pending offer for this artwork.");
        }

        // A purchase may have reserved the artwork while this offer was being saved.
        // If so, decline it right away, so an offer never stays open on an artwork that is not available.
        if (await offers.DeclineIfListingUnavailableAsync(id.Value))
        {
            return ServiceResult<OfferResponse>.Conflict("This artwork is no longer available.");
        }

        var created = await offers.GetByIdAsync(id.Value);
        if (created is null)
        {
            return ServiceResult<OfferResponse>.NotFound($"Offer {id.Value} was not found.");
        }

        var response = OfferResponseMapper.ToResponse(created);

        if (response.SellerId is int sellerId)
        {
            await notifications.NotifyAsync(
                sellerId,
                NotificationType.OfferReceived,
                $"{response.BuyerDisplayName} offered {response.Amount} EUR for \"{response.ArtworkTitle}\".",
                "/offers");
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return ServiceResult<OfferResponse>.Success(response);
    }

    private async Task<ServiceResult<OfferResponse>?> GetEligibilityErrorAsync(
        int listingId, int buyerId, CancellationToken cancellationToken)
    {
        if (!await offers.BuyerExistsAsync(buyerId, cancellationToken))
        {
            return ServiceResult<OfferResponse>.Unauthorized("A valid user account is required to make an offer.");
        }

        var listing = await offers.GetListingAsync(listingId, cancellationToken);
        if (listing is null)
        {
            return ServiceResult<OfferResponse>.NotFound("Artwork listing not found.");
        }

        if (listing.UserId is null)
        {
            return ServiceResult<OfferResponse>.BadRequest("This artwork does not have a seller.");
        }

        if (listing.UserId == buyerId)
        {
            return ServiceResult<OfferResponse>.Forbidden("You cannot make an offer on your own artwork.");
        }

        if (!listing.LocalPickupAvailable)
        {
            return ServiceResult<OfferResponse>.BadRequest("This artwork listing does not offer local pickup.");
        }

        if (!listing.IsAvailable)
        {
            return ServiceResult<OfferResponse>.Conflict("This artwork is no longer available.");
        }

        return null;
    }
}
