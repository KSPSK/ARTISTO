using ARTISTO.Data;
using ARTISTO.Models;
using Microsoft.EntityFrameworkCore;

namespace ARTISTO.Services;

public sealed class OrderLifecycleService(
    IOrderRepository orders,
    INotificationService notifications,
    ArtistoMetrics metrics) : IOrderLifecycleService
{
    public async Task<ServiceResult<OrderResponse>> ConfirmHandoverAsync(int id, int sellerId)
    {
        var order = await orders.GetByIdAsync(id);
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

        await notifications.NotifyAsync(
            order.BuyerId,
            NotificationType.OrderHandedOver,
            $"\"{order.ArtworkListing?.Title}\" was handed over. Please confirm that you received it.",
            $"/orders/{order.Id}");

        if (!await TrySaveAsync())
        {
            return ServiceResult<OrderResponse>.Conflict(OrderChangedMessage);
        }

        return ServiceResult<OrderResponse>.Success(OrderResponseMapper.ToResponse(order));
    }

    public async Task<ServiceResult<OrderResponse>> ConfirmReceiptAsync(int id, int buyerId)
    {
        var order = await orders.GetByIdAsync(id);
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

        await notifications.NotifyAsync(
            order.SellerId,
            NotificationType.OrderCompleted,
            $"{order.Buyer?.DisplayName} confirmed receipt of \"{order.ArtworkListing?.Title}\". The order is completed.",
            $"/orders/{order.Id}");

        if (!await TrySaveAsync())
        {
            return ServiceResult<OrderResponse>.Conflict(OrderChangedMessage);
        }

        metrics.RecordOrderCompleted();
        return ServiceResult<OrderResponse>.Success(OrderResponseMapper.ToResponse(order));
    }

    public async Task<ServiceResult<OrderResponse>> CancelOrderAsync(int id, CancelOrderRequest? request, int userId)
    {
        var order = await orders.GetByIdAsync(id);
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

        await notifications.NotifyAsync(
            otherPartyId,
            NotificationType.OrderCancelled,
            $"The order for \"{order.ArtworkListing?.Title}\" was cancelled.",
            $"/orders/{order.Id}");

        if (!await TrySaveAsync())
        {
            return ServiceResult<OrderResponse>.Conflict(OrderChangedMessage);
        }

        return ServiceResult<OrderResponse>.Success(OrderResponseMapper.ToResponse(order));
    }

    private const string OrderChangedMessage =
        "This order was changed by someone else at the same time. Refresh it and try again.";

    // Returns false when another request changed the same order or listing first.
    private async Task<bool> TrySaveAsync()
    {
        try
        {
            await orders.SaveChangesAsync();
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            return false;
        }
    }
}
