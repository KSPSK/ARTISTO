using ARTISTO.Models;

namespace ARTISTO.Services;

public record ModerationUser(int Id, string Username, string DisplayName, bool IsAdmin, bool IsBlocked);
public record ModerationListing(int Id, string Title, string CreatorName, ArtworkListingStatus Status);

public interface IModerationService
{
    Task<List<ModerationUser>> GetUsersAsync(string? search, CancellationToken token);
    Task<ServiceResult> SetBlockedAsync(int id, bool blocked, CancellationToken token);
    Task<List<ModerationListing>> GetListingsAsync(CancellationToken token);
    Task<bool> RemoveListingAsync(int id, CancellationToken token);
}
