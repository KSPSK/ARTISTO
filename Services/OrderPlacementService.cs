using ARTISTO.Data;
using ARTISTO.Models;
using Microsoft.EntityFrameworkCore;

namespace ARTISTO.Services;

public sealed class OrderPlacementService(
    IOrderRepository orders,
    IOfferRepository offers,
    INotificationService notifications,
    ArtistoDbContext db,
    ArtistoMetrics metrics) : IOrderPlacementService
{
    public async Task<ServiceResult<OrderResponse>> CreateOrderAsync(
        CreateOrderRequest request,
        int buyerId)
    {
        // Keep the order, offer changes and database notifications in one transaction.
        await using var transaction = await db.Database.BeginTransactionAsync();
        await db.LockListingAsync(request.ArtworkListingId);

        var openOffers = await offers.GetOpenOffersForListingAsync(
            request.ArtworkListingId,
            exceptOfferId: 0);

        foreach (var offer in openOffers)
        {
            offer.Status = OfferStatus.Declined;
            offer.RespondedAtUtc = DateTime.UtcNow;
        }

        var result = await PlaceOrderAsync(
            request.ArtworkListingId,
            buyerId,
            agreedPrice: null,
            pickupNotes: request.PickupNotes);

        if (!result.IsSuccess)
        {
            return result;
        }

        var order = result.Value!;

        // Also decline offers submitted after the initial list was loaded.
        var lateBuyerIds =
            await offers.DeclineOpenOffersIfListingUnavailableAsync(
                request.ArtworkListingId,
                exceptOfferId: 0);

        await notifications.NotifyAsync(
            order.SellerId,
            NotificationType.OrderPlaced,
            $"{order.BuyerDisplayName} ordered \"{order.ArtworkTitle}\".",
            $"/orders/{order.Id}");

        var declinedBuyerIds = openOffers
            .Select(offer => offer.BuyerId)
            .Concat(lateBuyerIds)
            .Where(id => id != buyerId)
            .Distinct();

        foreach (var declinedBuyerId in declinedBuyerIds)
        {
            await notifications.NotifyAsync(
                declinedBuyerId,
                NotificationType.OfferDeclined,
                $"Your offer for \"{order.ArtworkTitle}\" was declined because the artwork was bought by another buyer.",
                "/offers");
        }

        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        metrics.RecordOrderPlaced();

        return result;
    }

    public Task<ServiceResult<OrderResponse>> CreateOrderFromOfferAsync(int listingId, int buyerId, decimal agreedPrice)
    {
        return PlaceOrderAsync(listingId, buyerId, agreedPrice, pickupNotes: null);
    }

    private async Task<ServiceResult<OrderResponse>> PlaceOrderAsync(
        int listingId, int buyerId, decimal? agreedPrice, string? pickupNotes)
    {
        if (!await orders.UserExistsAsync(buyerId))
        {
            return ServiceResult<OrderResponse>.Unauthorized("A valid user account is required to place an order.");
        }

        var listing = await orders.GetListingWithUserAsync(listingId);
        if (listing is null)
        {
            return ServiceResult<OrderResponse>.NotFound($"Artwork listing {listingId} was not found.");
        }

        if (listing.UserId is null || listing.User is null)
        {
            return ServiceResult<OrderResponse>.BadRequest("This artwork listing has no seller and cannot be ordered.");
        }

        if (listing.UserId == buyerId)
        {
            return ServiceResult<OrderResponse>.BadRequest("You cannot order your own artwork listing.");
        }

        if (!listing.LocalPickupAvailable)
        {
            return ServiceResult<OrderResponse>.BadRequest("This artwork listing does not offer local pickup and cannot be ordered.");
        }

        if (listing.Status != ArtworkListingStatus.Available)
        {
            return ServiceResult<OrderResponse>.Conflict(
                $"This artwork listing is currently {listing.Status.ToString().ToLowerInvariant()} and cannot be ordered.");
        }

        var buyer = await orders.GetUserByIdAsync(buyerId);
        if (buyer is null)
        {
            return ServiceResult<OrderResponse>.Unauthorized("Buyer account not found.");
        }

        var sellerId = listing.UserId.Value;
        var seller = listing.User;

        var order = new Order
        {
            ArtworkListingId = listing.Id,
            ArtworkListing = listing,
            BuyerId = buyerId,
            Buyer = buyer,
            SellerId = sellerId,
            Seller = seller,
            Price = agreedPrice ?? listing.Price,
            Status = OrderStatus.Pending,
            PickupNotes = pickupNotes?.Trim(),
            CreatedAtUtc = DateTime.UtcNow
        };

        listing.Status = ArtworkListingStatus.Reserved;

        await orders.AddAsync(order);

        try
        {
            await orders.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            return ServiceResult<OrderResponse>.Conflict(
                "This artwork listing was already reserved by another concurrent order.");
        }

        return ServiceResult<OrderResponse>.Success(OrderResponseMapper.ToResponse(order));
    }
}
