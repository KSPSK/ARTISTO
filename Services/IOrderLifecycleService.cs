using ARTISTO.Models;

namespace ARTISTO.Services;

public interface IOrderLifecycleService
{
    Task<ServiceResult<OrderResponse>> ConfirmHandoverAsync(int id, int sellerId);
    Task<ServiceResult<OrderResponse>> ConfirmReceiptAsync(int id, int buyerId);
    Task<ServiceResult<OrderResponse>> CancelOrderAsync(int id, CancelOrderRequest? request, int userId);
}
