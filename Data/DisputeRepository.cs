using ARTISTO.Models;
using Microsoft.EntityFrameworkCore;

namespace ARTISTO.Data;

public class DisputeRepository : IDisputeRepository
{
    private readonly ArtistoDbContext _context;

    public DisputeRepository(ArtistoDbContext context)
    {
        _context = context;
    }

    public async Task<User?> GetUserByIdAsync(int userId)
    {
        return await _context.Users.FindAsync(userId);
    }

    public async Task<Order?> GetOrderWithListingAsync(int orderId)
    {
        return await _context.Orders
            .Include(o => o.ArtworkListing)
            .FirstOrDefaultAsync(o => o.Id == orderId);
    }

    public async Task<bool> ExistsForOrderAsync(int orderId)
    {
        return await _context.Disputes.AnyAsync(d => d.OrderId == orderId);
    }

    public async Task<Dispute?> GetByIdAsync(int id, bool track = false)
    {
        var query = QueryWithDetails();
        return await (track ? query : query.AsNoTracking()).FirstOrDefaultAsync(d => d.Id == id);
    }

    public async Task<Dispute?> GetByOrderIdAsync(int orderId)
    {
        return await QueryWithDetails().AsNoTracking().FirstOrDefaultAsync(d => d.OrderId == orderId);
    }

    public async Task<List<Dispute>> GetAllAsync(DisputeStatus? status)
    {
        var query = QueryWithDetails().AsNoTracking();
        if (status.HasValue)
        {
            query = query.Where(d => d.Status == status.Value);
        }

        return await query
            .OrderBy(d => d.Status)
            .ThenByDescending(d => d.CreatedAtUtc)
            .ThenByDescending(d => d.Id)
            .ToListAsync();
    }

    public async Task AddAsync(Dispute dispute)
    {
        await _context.Disputes.AddAsync(dispute);
    }

    public async Task SaveChangesAsync()
    {
        await _context.SaveChangesAsync();
    }

    private IQueryable<Dispute> QueryWithDetails()
    {
        return _context.Disputes
            .Include(d => d.Order!)
                .ThenInclude(o => o.ArtworkListing)
            .Include(d => d.Reporter)
            .Include(d => d.ResolvedByAdmin);
    }
}
