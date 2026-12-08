using ARTISTO.Models;

namespace ARTISTO.Data;

public interface IDisputeRepository
{
    Task<User?> GetUserByIdAsync(int userId);
    Task<Order?> GetOrderWithListingAsync(int orderId);
    Task<bool> ExistsForOrderAsync(int orderId);
    Task<Dispute?> GetByIdAsync(int id, bool track = false);
    Task<Dispute?> GetByOrderIdAsync(int orderId);
    Task<List<Dispute>> GetAllAsync(DisputeStatus? status);
    Task AddAsync(Dispute dispute);
    Task SaveChangesAsync();
}
