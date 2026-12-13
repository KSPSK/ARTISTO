using ARTISTO.Data;
using ARTISTO.Models;
using Microsoft.EntityFrameworkCore;

namespace ARTISTO.Services;

public class OrderService : IOrderService
{
    private readonly IOrderRepository _orderRepository;
    private readonly IOfferRepository _offerRepository;
    private readonly INotificationService _notificationService;
    private readonly ArtistoDbContext _db;
    private readonly ArtistoMetrics _metrics;

    public OrderService(
        IOrderRepository orderRepository,
        IOfferRepository offerRepository,
        INotificationService notificationService,
        ArtistoDbContext db,
        ArtistoMetrics metrics)
    {
        _orderRepository = orderRepository;
        _offerRepository = offerRepository;
        _notificationService = notificationService;
        _db = db;
        _metrics = metrics;
    }

    public async Task<ServiceResult<List<OrderResponse>>> GetMyOrdersAsync(int userId, string? role)
    {
        var trimmedRole = role?.Trim();

        if (!string.IsNullOrEmpty(trimmedRole)
            && !string.Equals(trimmedRole, "buyer", StringComparison.OrdinalIgnoreCase)
            && !string.Equals(trimmedRole, "seller", StringComparison.OrdinalIgnoreCase))
        {
            return ServiceResult<List<OrderResponse>>.BadRequest("Role must be either 'buyer' or 'seller'.");
        }

        var orders = await _orderRepository.GetOrdersForUserAsync(userId, trimmedRole);
        return ServiceResult<List<OrderResponse>>.Success(orders.Select(ToResponse).ToList());
    }

    public async Task<ServiceResult<OrderResponse>> GetByIdAsync(int id, int userId)
    {
        var order = await _orderRepository.GetByIdAsync(id);
        if (order is null)
        {
            return ServiceResult<OrderResponse>.NotFound($"Order {id} was not found.");
        }

        if (order.BuyerId != userId && order.SellerId != userId)
        {
            return ServiceResult<OrderResponse>.Forbidden();
        }

        return ServiceResult<OrderResponse>.Success(ToResponse(order));
    }

    public async Task<ServiceResult<OrderResponse>> CreateOrderAsync(
        CreateOrderRequest request,
        int buyerId)
    {
        // Keep the order, offer changes and database notifications in one transaction.
        await using var transaction = await _db.Database.BeginTransactionAsync();
        await _db.LockListingAsync(request.ArtworkListingId);

        var openOffers = await _offerRepository.GetOpenOffersForListingAsync(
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
            await _offerRepository.DeclineOpenOffersIfListingUnavailableAsync(
                request.ArtworkListingId,
                exceptOfferId: 0);

        await _notificationService.NotifyAsync(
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
            await _notificationService.NotifyAsync(
                declinedBuyerId,
                NotificationType.OfferDeclined,
                $"Your offer for \"{order.ArtworkTitle}\" was declined because the artwork was bought by another buyer.",
                "/offers");
        }

        await _db.SaveChangesAsync();
        await transaction.CommitAsync();
        _metrics.RecordOrderPlaced();

        return result;
    }

    public Task<ServiceResult<OrderResponse>> CreateOrderFromOfferAsync(int listingId, int buyerId, decimal agreedPrice)
    {
        return PlaceOrderAsync(listingId, buyerId, agreedPrice, pickupNotes: null);
    }

    private async Task<ServiceResult<OrderResponse>> PlaceOrderAsync(
        int listingId, int buyerId, decimal? agreedPrice, string? pickupNotes)
    {
        if (!await _orderRepository.UserExistsAsync(buyerId))
        {
            return ServiceResult<OrderResponse>.Unauthorized("A valid user account is required to place an order.");
        }

        var listing = await _orderRepository.GetListingWithUserAsync(listingId);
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

        var buyer = await _orderRepository.GetUserByIdAsync(buyerId);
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

        await _orderRepository.AddAsync(order);

        try
        {
            await _orderRepository.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            return ServiceResult<OrderResponse>.Conflict(
                "This artwork listing was already reserved by another concurrent order.");
        }

        return ServiceResult<OrderResponse>.Success(ToResponse(order));
    }

    public async Task<ServiceResult<OrderResponse>> ConfirmHandoverAsync(int id, int sellerId)
    {
        var order = await _orderRepository.GetByIdAsync(id);
        if (order is null)
        {
            return ServiceResult<OrderResponse>.NotFound($"Order {id} was not found.");
        }

        if (order.SellerId != sellerId)
        {
            return ServiceResult<OrderResponse>.Forbidden();
        }

        if (order.Status != OrderStatus.Pending)
        {
            return ServiceResult<OrderResponse>.BadRequest(
                $"Handover can only be confirmed for pending orders. Current status: {order.Status}.");
        }

        order.Status = OrderStatus.HandedOver;
        order.HandedOverAtUtc = DateTime.UtcNow;

        await _notificationService.NotifyAsync(
            order.BuyerId,
            NotificationType.OrderHandedOver,
            $"\"{order.ArtworkListing?.Title}\" was handed over. Please confirm that you received it.",
            $"/orders/{order.Id}");

        if (!await TrySaveAsync())
        {
            return ServiceResult<OrderResponse>.Conflict(OrderChangedMessage);
        }

        return ServiceResult<OrderResponse>.Success(ToResponse(order));
    }

    public async Task<ServiceResult<OrderResponse>> ConfirmReceiptAsync(int id, int buyerId)
    {
        var order = await _orderRepository.GetByIdAsync(id);
        if (order is null)
        {
            return ServiceResult<OrderResponse>.NotFound($"Order {id} was not found.");
        }

        if (order.BuyerId != buyerId)
        {
            return ServiceResult<OrderResponse>.Forbidden();
        }

        if (order.Status != OrderStatus.HandedOver)
        {
            return ServiceResult<OrderResponse>.BadRequest(
                $"Order receipt can only be confirmed after the seller has handed it over. Current status: {order.Status}.");
        }

        order.Status = OrderStatus.Completed;
        order.CompletedAtUtc = DateTime.UtcNow;

        if (order.ArtworkListing is not null)
        {
            order.ArtworkListing.Status = ArtworkListingStatus.Sold;
        }

        await _notificationService.NotifyAsync(
            order.SellerId,
            NotificationType.OrderCompleted,
            $"{order.Buyer?.DisplayName} confirmed receipt of \"{order.ArtworkListing?.Title}\". The order is completed.",
            $"/orders/{order.Id}");

        if (!await TrySaveAsync())
        {
            return ServiceResult<OrderResponse>.Conflict(OrderChangedMessage);
        }

        _metrics.RecordOrderCompleted();
        return ServiceResult<OrderResponse>.Success(ToResponse(order));
    }

    public async Task<ServiceResult<OrderResponse>> CancelOrderAsync(int id, CancelOrderRequest? request, int userId)
    {
        var order = await _orderRepository.GetByIdAsync(id);
        if (order is null)
        {
            return ServiceResult<OrderResponse>.NotFound($"Order {id} was not found.");
        }

        if (order.BuyerId != userId && order.SellerId != userId)
        {
            return ServiceResult<OrderResponse>.Forbidden();
        }

        if (order.Status != OrderStatus.Pending)
        {
            return ServiceResult<OrderResponse>.BadRequest(
                $"Only pending orders can be cancelled. Current status is '{order.Status}'.");
        }

        order.Status = OrderStatus.Cancelled;
        order.CancelledAtUtc = DateTime.UtcNow;
        order.CancellationReason = string.IsNullOrWhiteSpace(request?.Reason)
            ? null
            : request.Reason.Trim();

        if (order.ArtworkListing is not null)
        {
            order.ArtworkListing.Status = ArtworkListingStatus.Available;
        }

        var otherPartyId = userId == order.BuyerId
            ? order.SellerId
            : order.BuyerId;

        await _notificationService.NotifyAsync(
            otherPartyId,
            NotificationType.OrderCancelled,
            $"The order for \"{order.ArtworkListing?.Title}\" was cancelled.",
            $"/orders/{order.Id}");

        if (!await TrySaveAsync())
        {
            return ServiceResult<OrderResponse>.Conflict(OrderChangedMessage);
        }

        return ServiceResult<OrderResponse>.Success(ToResponse(order));
    }

    private const string OrderChangedMessage =
        "This order was changed by someone else at the same time. Refresh it and try again.";

    // Returns false when another request changed the same order or listing first.
    private async Task<bool> TrySaveAsync()
    {
        try
        {
            await _orderRepository.SaveChangesAsync();
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            return false;
        }
    }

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
