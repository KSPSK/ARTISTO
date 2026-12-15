using ARTISTO.Extensions;
using ARTISTO.Models;
using Microsoft.EntityFrameworkCore;

namespace ARTISTO.Data;

public class ArtworkListingRepository : IArtworkListingRepository
{
    private readonly ArtistoDbContext _context;

    private readonly IOfferRepository _offers;

    public ArtworkListingRepository(ArtistoDbContext context, IOfferRepository offers)
    {
        _context = context;
        _offers = offers;
    }

    public async Task<List<ArtworkListing>> GetAllAsync(
        string? search = null,
        ArtworkCategory? category = null,
        decimal? maxPrice = null)
    {
        var query = _context.VisibleListings
            .AsNoTracking()
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var trimmed = search.Trim();
            query = query.Where(item =>
                (item.Title != null && EF.Functions.ILike(item.Title, $"%{trimmed}%")) ||
                (item.CreatorName != null && EF.Functions.ILike(item.CreatorName, $"%{trimmed}%")));
        }

        query = query.Filter(
            category: category,
            maxPrice: maxPrice);

        return await query.ToListAsync();
    }

    public async Task<ArtworkListing?> GetByIdAsync(int id)
    {
        return await _context.VisibleListings.SingleOrDefaultAsync(x => x.Id == id);
    }

    public Task<ArtworkImage?> GetImageAsync(int id)
    {
        return _context.ArtworkImages.AsNoTracking().SingleOrDefaultAsync(image =>
            image.ArtworkListingId == id && _context.VisibleListings.Any(listing => listing.Id == id));
    }

    public async Task SetImageAsync(ArtworkImage image)
    {
        var updated = await _context.ArtworkImages.Where(existing => existing.ArtworkListingId == image.ArtworkListingId)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(existing => existing.Content, image.Content)
                .SetProperty(existing => existing.ContentType, image.ContentType));

        if (updated == 0)
        {
            _context.ArtworkImages.Add(image);
        }
    }

    public Task RemoveImageAsync(int id)
    {
        return _context.ArtworkImages.Where(image => image.ArtworkListingId == id).ExecuteDeleteAsync();
    }

    public async Task<bool> RemoveAsync(int id, int? ownerId, CancellationToken token = default)
    {
        await using var transaction = await _context.Database.BeginTransactionAsync(token);
        await _context.LockListingAsync(id, token);
        var listing = _context.VisibleListings.Where(x => x.Id == id);
        if (ownerId.HasValue)
        {
            listing = listing.Where(x => x.UserId == ownerId);
        }

        // Keep moderated listings and all listings referenced by order history.
        var preserve = !ownerId.HasValue ||
            await _context.Orders.AnyAsync(o => o.ArtworkListingId == id, token);
        var removed = preserve
            ? await listing.ExecuteUpdateAsync(s => s.SetProperty(x => x.IsRemoved, true), token)
            : await listing.ExecuteDeleteAsync(token);
        if (removed == 0)
        {
            return false;
        }

        if (preserve)
        {
            await _offers.DeclineOpenOffersIfListingUnavailableAsync(id, exceptOfferId: 0);
        }

        await transaction.CommitAsync(token);
        return true;
    }

    public async Task<bool> UserExistsAsync(int userId)
    {
        return await _context.Users.AnyAsync(u => u.Id == userId);
    }

    public async Task AddAsync(ArtworkListing listing)
    {
        await _context.ArtworkListings.AddAsync(listing);
    }

    public async Task SaveChangesAsync()
    {
        await _context.SaveChangesAsync();
    }
}
