using ARTISTO.Data;
using ARTISTO.Models;

namespace ARTISTO.Services;

public sealed class OrderQueries(IOrderRepository orders) : IOrderQueries
{
    public async Task<ServiceResult<List<OrderResponse>>> GetMyOrdersAsync(int userId, string? role)
    {
        var trimmedRole = role?.Trim();

        if (!string.IsNullOrEmpty(trimmedRole)
            && !string.Equals(trimmedRole, "buyer", StringComparison.OrdinalIgnoreCase)
            && !string.Equals(trimmedRole, "seller", StringComparison.OrdinalIgnoreCase))
        {
            return ServiceResult<List<OrderResponse>>.BadRequest("Role must be either 'buyer' or 'seller'.");
        }

        var results = await orders.GetOrdersForUserAsync(userId, trimmedRole);
        return ServiceResult<List<OrderResponse>>.Success(results.Select(OrderResponseMapper.ToResponse).ToList());
    }

    public async Task<ServiceResult<OrderResponse>> GetByIdAsync(int id, int userId)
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

        return ServiceResult<OrderResponse>.Success(OrderResponseMapper.ToResponse(order));
    }
}
