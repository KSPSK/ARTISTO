using ARTISTO.Models;

namespace ARTISTO.Services;

public interface IOrderPlacementService
{
    Task<ServiceResult<OrderResponse>> CreateOrderAsync(CreateOrderRequest request, int buyerId);
    Task<ServiceResult<OrderResponse>> CreateOrderFromOfferAsync(int listingId, int buyerId, decimal agreedPrice);
}
