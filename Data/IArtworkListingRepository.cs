using ARTISTO.Models;

namespace ARTISTO.Data;

public interface IArtworkListingRepository
{
    Task<List<ArtworkListing>> GetAllAsync(
        string? search = null,
        ArtworkCategory? category = null,
        decimal? maxPrice = null);
    Task<ArtworkListing?> GetByIdAsync(int id);
    Task<ArtworkImage?> GetImageAsync(int id);
    Task SetImageAsync(ArtworkImage image);
    Task RemoveImageAsync(int id);
    Task<bool> RemoveAsync(int id, int? ownerId, CancellationToken token = default);
    Task<bool> UserExistsAsync(int userId);
    Task AddAsync(ArtworkListing listing);
    Task SaveChangesAsync();
}
