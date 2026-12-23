using ARTISTO.Models;

namespace ARTISTO.Services;

public interface IOrderQueries
{
    Task<ServiceResult<List<OrderResponse>>> GetMyOrdersAsync(int userId, string? role);
    Task<ServiceResult<OrderResponse>> GetByIdAsync(int id, int userId);
}
