using ARTISTO.Data;
using Microsoft.EntityFrameworkCore;

namespace ARTISTO.Services;

public sealed class ModerationService(ArtistoDbContext db, IOfferRepository offers) : IModerationService
{
    public Task<List<ModerationUser>> GetUsersAsync(string? search, CancellationToken token)
    {
        var users = db.Users.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            users = users.Where(u => u.Username.ToLower().Contains(term)
                || u.DisplayName.ToLower().Contains(term));
        }

        return users.OrderBy(u => u.DisplayName).ThenBy(u => u.Id)
            .Select(u => new ModerationUser(u.Id, u.Username, u.DisplayName, u.IsAdmin, u.IsBlocked))
            .ToListAsync(token);
    }

    public async Task<ServiceResult> SetBlockedAsync(int id, bool blocked, CancellationToken token)
    {
        // Revoke existing sessions permanently, even if the account is later unblocked.
        var changed = await db.Users.Where(u => u.Id == id && !u.IsAdmin && u.IsBlocked != blocked)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(u => u.IsBlocked, blocked)
                .SetProperty(u => u.SessionVersion, u => u.SessionVersion + 1), token);
        if (changed > 0)
        {
            return ServiceResult.Success();
        }

        var user = await db.Users.Where(u => u.Id == id).Select(u => new { u.IsAdmin }).SingleOrDefaultAsync(token);
        if (user is null)
        {
            return ServiceResult.NotFound("User not found.");
        }

        return user.IsAdmin ? ServiceResult.Forbidden() : ServiceResult.Success();
    }

    public Task<List<ModerationListing>> GetListingsAsync(CancellationToken token)
    {
        return db.VisibleListings.OrderByDescending(x => x.Id)
            .Select(x => new ModerationListing(x.Id, x.Title, x.CreatorName, x.Status))
            .ToListAsync(token);
    }

    public async Task<bool> RemoveListingAsync(int id, CancellationToken token)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(token);
        await db.LockListingAsync(id, token);
        var removed = await db.VisibleListings.Where(x => x.Id == id)
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.IsRemoved, true), token);
        if (removed == 0)
        {
            return false;
        }

        await offers.DeclineOpenOffersIfListingUnavailableAsync(id, exceptOfferId: 0);
        await transaction.CommitAsync(token);
        return true;
    }
}
