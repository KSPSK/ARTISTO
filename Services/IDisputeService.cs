using ARTISTO.Models;

namespace ARTISTO.Services;

public interface IDisputeService
{
    Task<ServiceResult<DisputeResponse>> CreateDisputeAsync(int orderId, CreateDisputeRequest request, int reporterId);
    Task<ServiceResult<DisputeResponse>> GetByOrderIdAsync(int orderId, int userId);
    Task<ServiceResult<List<DisputeResponse>>> GetAllAsync(string? status, int userId);
    Task<ServiceResult<DisputeResponse>> ResolveDisputeAsync(int id, ResolveDisputeRequest request, int adminUserId);
}
