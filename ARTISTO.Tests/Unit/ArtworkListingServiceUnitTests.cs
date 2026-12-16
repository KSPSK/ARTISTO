using ARTISTO.Data;
using ARTISTO.Models;
using ARTISTO.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace ARTISTO.Tests;

public class ArtworkListingServiceUnitTests
{
    private const int OwnerId = 10;
    private const int OtherUserId = 11;

    [Fact]
    public async Task GetAll_ForwardsFiltersToRepository()
    {
        var expected = new List<ArtworkListing>
        {
            NewListing(id: 1, title: "Morning fog")
        };
        var repository = new FakeArtworkListingRepository { Listings = expected };
        var service = new ArtworkListingService(repository, new FakeArtworkImageService(), null!);

        var result = await service.GetAllAsync(search: "fog", category: ArtworkCategory.Painting, maxPrice: 200m);

        Assert.Same(expected, result);
        Assert.Equal("fog", repository.LastSearch);
        Assert.Equal(ArtworkCategory.Painting, repository.LastCategory);
        Assert.Equal(200m, repository.LastMaxPrice);
    }

    [Fact]
    public async Task GetById_ReturnsListingWhenFoundAndNullWhenMissing()
    {
        var listing = NewListing(id: 5);
        var repository = new FakeArtworkListingRepository { ExistingListing = listing };
        var service = new ArtworkListingService(repository, new FakeArtworkImageService(), null!);

        Assert.Same(listing, await service.GetByIdAsync(5));
        Assert.Null(await service.GetByIdAsync(99));
    }

    [Fact]
    public async Task GetImage_ReturnsImageFromRepository()
    {
        var image = new ArtworkImage
        {
            ArtworkListingId = 5,
            ContentType = "image/png",
            Content = [1, 2, 3]
        };
        var repository = new FakeArtworkListingRepository { StoredImage = image };
        var service = new ArtworkListingService(repository, new FakeArtworkImageService(), null!);

        Assert.Same(image, await service.GetImageAsync(5));
        Assert.Null(await service.GetImageAsync(99));
    }

    [Fact]
    public async Task CreateListing_WhenUserDoesNotExist_ReturnsUnauthorized()
    {
        var repository = new FakeArtworkListingRepository { UserExists = false };
        var service = new ArtworkListingService(repository, new FakeArtworkImageService(), null!);
        var request = new ArtworkListingWriteRequest
        {
            Title = "Sunset",
            CreatorName = "Alice",
            Price = 120m,
            Category = ArtworkCategory.Painting
        };

        var result = await service.CreateAsync(request, userId: 42);

        Assert.Equal(ServiceStatus.Unauthorized, result.Status);
        Assert.False(repository.SavedChanges);
    }

    [Fact]
    public async Task CreateListing_WhenUserExists_SavesListingWithRequestFields()
    {
        var repository = new FakeArtworkListingRepository { UserExists = true };
        var service = new ArtworkListingService(repository, new FakeArtworkImageService(), null!);
        var request = new ArtworkListingWriteRequest
        {
            Title = "Sunset",
            Description = "Oil on canvas",
            CreatorName = "Alice",
            Price = 120m,
            Category = ArtworkCategory.Painting,
            LocalPickupAvailable = true
        };

        var result = await service.CreateAsync(request, userId: OwnerId);

        Assert.Equal(ServiceStatus.Success, result.Status);
        Assert.True(repository.SavedChanges);
        Assert.NotNull(repository.AddedListing);
        Assert.Same(repository.AddedListing, result.Value);
        Assert.Equal("Sunset", result.Value!.Title);
        Assert.Equal("Oil on canvas", result.Value.Description);
        Assert.Equal("Alice", result.Value.CreatorName);
        Assert.Equal(120m, result.Value.Price);
        Assert.Equal(ArtworkCategory.Painting, result.Value.Category);
        Assert.True(result.Value.LocalPickupAvailable);
        Assert.Equal(OwnerId, result.Value.UserId);
    }

    [Fact]
    public async Task UpdateListing_WhenListingDoesNotExist_ReturnsNotFound()
    {
        var repository = new FakeArtworkListingRepository();
        var service = new ArtworkListingService(repository, new FakeArtworkImageService(), null!);

        var result = await service.UpdateAsync(id: 5, ValidUpdateRequest(), userId: OwnerId);

        Assert.Equal(ServiceStatus.NotFound, result.Status);
        Assert.False(repository.SavedChanges);
    }

    [Fact]
    public async Task UpdateListing_WhenCallerIsNotOwner_ReturnsForbidden()
    {
        var repository = new FakeArtworkListingRepository
        {
            ExistingListing = new ArtworkListing
            {
                Id = 5,
                UserId = OwnerId,
                Title = "Original Title",
                Price = 50m,
                Status = ArtworkListingStatus.Available
            }
        };
        var service = new ArtworkListingService(repository, new FakeArtworkImageService(), null!);
        var request = new ArtworkListingWriteRequest
        {
            Title = "Updated Title",
            CreatorName = "Alice",
            Price = 50m
        };

        var result = await service.UpdateAsync(id: 5, request, userId: 99);

        Assert.Equal(ServiceStatus.Forbidden, result.Status);
        Assert.False(repository.SavedChanges);
    }

    [Fact]
    public async Task UpdateListing_WhenListingHasNoOwner_ReturnsForbidden()
    {
        var repository = new FakeArtworkListingRepository
        {
            ExistingListing = NewListing(id: 5, userId: null)
        };
        var service = new ArtworkListingService(repository, new FakeArtworkImageService(), null!);

        var result = await service.UpdateAsync(id: 5, ValidUpdateRequest(), userId: OwnerId);

        Assert.Equal(ServiceStatus.Forbidden, result.Status);
        Assert.False(repository.SavedChanges);
    }

    [Fact]
    public async Task UpdateListing_ChangingPriceWhileReserved_ReturnsConflict()
    {
        var repository = new FakeArtworkListingRepository
        {
            ExistingListing = new ArtworkListing
            {
                Id = 5,
                UserId = OwnerId,
                Title = "Reserved Painting",
                Price = 50m,
                Status = ArtworkListingStatus.Reserved
            }
        };
        var service = new ArtworkListingService(repository, new FakeArtworkImageService(), null!);
        var request = new ArtworkListingWriteRequest
        {
            Title = "Reserved Painting",
            CreatorName = "Alice",
            Price = 80m
        };

        var result = await service.UpdateAsync(id: 5, request, userId: OwnerId);

        Assert.Equal(ServiceStatus.Conflict, result.Status);
        Assert.False(repository.SavedChanges);
    }

    [Fact]
    public async Task UpdateListing_ChangingLocalPickupWhileReserved_ReturnsConflict()
    {
        var repository = new FakeArtworkListingRepository
        {
            ExistingListing = NewListing(
                id: 5,
                price: 50m,
                status: ArtworkListingStatus.Reserved,
                localPickupAvailable: false)
        };
        var service = new ArtworkListingService(repository, new FakeArtworkImageService(), null!);
        var request = new ArtworkListingWriteRequest
        {
            Title = "Reserved Painting",
            CreatorName = "Alice",
            Price = 50m,
            LocalPickupAvailable = true
        };

        var result = await service.UpdateAsync(id: 5, request, userId: OwnerId);

        Assert.Equal(ServiceStatus.Conflict, result.Status);
        Assert.False(repository.SavedChanges);
    }

    [Fact]
    public async Task UpdateListing_ChangingNonLockedFieldsWhileReserved_Succeeds()
    {
        var existing = NewListing(
            id: 5,
            price: 50m,
            status: ArtworkListingStatus.Reserved,
            localPickupAvailable: true);
        var repository = new FakeArtworkListingRepository { ExistingListing = existing };
        var service = new ArtworkListingService(repository, new FakeArtworkImageService(), null!);
        var request = new ArtworkListingWriteRequest
        {
            Title = "Updated Title",
            Description = "Updated Description",
            CreatorName = "Alice Updated",
            Price = 50m,
            Category = ArtworkCategory.Sculpture,
            LocalPickupAvailable = true
        };

        var result = await service.UpdateAsync(id: 5, request, userId: OwnerId);

        Assert.Equal(ServiceStatus.Success, result.Status);
        Assert.True(repository.SavedChanges);
        Assert.Equal("Updated Title", existing.Title);
        Assert.Equal("Updated Description", existing.Description);
        Assert.Equal("Alice Updated", existing.CreatorName);
        Assert.Equal(ArtworkCategory.Sculpture, existing.Category);
    }

    [Fact]
    public async Task UpdateListing_WhenAvailable_UpdatesAllFields()
    {
        var existing = NewListing(id: 5, price: 50m, status: ArtworkListingStatus.Available, localPickupAvailable: false);
        var repository = new FakeArtworkListingRepository { ExistingListing = existing };
        var service = new ArtworkListingService(repository, new FakeArtworkImageService(), null!);
        var request = new ArtworkListingWriteRequest
        {
            Title = "New Title",
            Description = "New Description",
            CreatorName = "Bob",
            Price = 95m,
            Category = ArtworkCategory.Photography,
            LocalPickupAvailable = true
        };

        var result = await service.UpdateAsync(id: 5, request, userId: OwnerId);

        Assert.Equal(ServiceStatus.Success, result.Status);
        Assert.True(repository.SavedChanges);
        Assert.Equal("New Title", existing.Title);
        Assert.Equal("New Description", existing.Description);
        Assert.Equal("Bob", existing.CreatorName);
        Assert.Equal(95m, existing.Price);
        Assert.Equal(ArtworkCategory.Photography, existing.Category);
        Assert.True(existing.LocalPickupAvailable);
    }

    [Fact]
    public async Task UpdateListing_WhenConcurrencyConflictOccurs_ReturnsConflict()
    {
        var repository = new FakeArtworkListingRepository
        {
            ExistingListing = NewListing(id: 5),
            SaveException = new DbUpdateConcurrencyException("Listing changed concurrently.")
        };
        var service = new ArtworkListingService(repository, new FakeArtworkImageService(), null!);

        var result = await service.UpdateAsync(id: 5, ValidUpdateRequest(), userId: OwnerId);

        Assert.Equal(ServiceStatus.Conflict, result.Status);
    }

    [Fact]
    public async Task DeleteListing_WhenListingDoesNotExist_ReturnsNotFound()
    {
        var repository = new FakeArtworkListingRepository();
        var service = new ArtworkListingService(repository, new FakeArtworkImageService(), null!);

        var result = await service.DeleteAsync(id: 7, userId: OwnerId);

        Assert.Equal(ServiceStatus.NotFound, result.Status);
        Assert.False(repository.RemovedListing);
    }

    [Fact]
    public async Task DeleteListing_WhenNotOwner_ReturnsForbidden()
    {
        var repository = new FakeArtworkListingRepository
        {
            ExistingListing = new ArtworkListing
            {
                Id = 7,
                UserId = OwnerId,
                Title = "Ordered Artwork",
                ImageUrl = "/api/artworklistings/7/image"
            }
        };
        var service = new ArtworkListingService(repository, new FakeArtworkImageService(), null!);

        var result = await service.DeleteAsync(id: 7, userId: OtherUserId);

        Assert.Equal(ServiceStatus.Forbidden, result.Status);
        Assert.False(repository.RemovedListing);
        Assert.False(repository.SavedChanges);
    }

    [Fact]
    public async Task DeleteListing_WhenListingHasNoOwner_ReturnsForbidden()
    {
        var repository = new FakeArtworkListingRepository
        {
            ExistingListing = NewListing(id: 7, userId: null)
        };
        var service = new ArtworkListingService(repository, new FakeArtworkImageService(), null!);

        var result = await service.DeleteAsync(id: 7, userId: OwnerId);

        Assert.Equal(ServiceStatus.Forbidden, result.Status);
        Assert.False(repository.RemovedListing);
    }

    [Fact]
    public async Task DeleteListing_WhenOwnerAndRemoved_ReturnsSuccess()
    {
        var repository = new FakeArtworkListingRepository
        {
            ExistingListing = NewListing(id: 7),
            RemoveResult = true
        };
        var service = new ArtworkListingService(repository, new FakeArtworkImageService(), null!);

        var result = await service.DeleteAsync(id: 7, userId: OwnerId);

        Assert.Equal(ServiceStatus.Success, result.Status);
        Assert.True(repository.RemovedListing);
    }

    [Fact]
    public async Task DeleteListing_WhenRemoveReturnsFalse_ReturnsNotFound()
    {
        var repository = new FakeArtworkListingRepository
        {
            ExistingListing = NewListing(id: 7),
            RemoveResult = false
        };
        var service = new ArtworkListingService(repository, new FakeArtworkImageService(), null!);

        var result = await service.DeleteAsync(id: 7, userId: OwnerId);

        Assert.Equal(ServiceStatus.NotFound, result.Status);
        Assert.True(repository.RemovedListing);
    }

    [Fact]
    public async Task UploadImage_WhenListingDoesNotExist_ReturnsNotFound()
    {
        var repository = new FakeArtworkListingRepository();
        var service = new ArtworkListingService(repository, new FakeArtworkImageService(), null!);
        var file = new FormFile(Stream.Null, 0, 0, "image", "photo.jpg");

        var result = await service.UploadImageAsync(id: 3, file, userId: OwnerId);

        Assert.Equal(ServiceStatus.NotFound, result.Status);
        Assert.False(repository.SavedChanges);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(OtherUserId)]
    public async Task UploadImage_WhenCallerIsNotOwnerOrListingIsOwnerless_ReturnsForbidden(int? listingOwnerId)
    {
        var repository = new FakeArtworkListingRepository
        {
            ExistingListing = NewListing(id: 3, userId: listingOwnerId)
        };
        var service = new ArtworkListingService(repository, new FakeArtworkImageService(), null!);
        var file = new FormFile(Stream.Null, 0, 0, "image", "photo.jpg");

        var result = await service.UploadImageAsync(id: 3, file, userId: OwnerId);

        Assert.Equal(ServiceStatus.Forbidden, result.Status);
        Assert.False(repository.SavedChanges);
    }

    [Fact]
    public async Task UploadImage_WhenImageIsNull_ReturnsBadRequest()
    {
        var repository = new FakeArtworkListingRepository
        {
            ExistingListing = NewListing(id: 3)
        };
        var service = new ArtworkListingService(repository, new FakeArtworkImageService(), null!);

        var result = await service.UploadImageAsync(id: 3, image: null, userId: OwnerId);

        Assert.Equal(ServiceStatus.BadRequest, result.Status);
        Assert.False(repository.SavedChanges);
    }

    [Fact]
    public async Task UploadImage_WhenValidationExceptionIsThrown_ReturnsBadRequestWithMessage()
    {
        var repository = new FakeArtworkListingRepository
        {
            ExistingListing = new ArtworkListing { Id = 3, UserId = OwnerId, Title = "Portrait" }
        };
        var images = new FakeArtworkImageService
        {
            ExceptionToThrow = new ArtworkImageValidationException("The image must be 5 MB or smaller.")
        };
        var service = new ArtworkListingService(repository, images, null!);
        var file = new FormFile(Stream.Null, 0, 0, "image", "oversized.jpg");

        var result = await service.UploadImageAsync(id: 3, file, userId: OwnerId);

        Assert.Equal(ServiceStatus.BadRequest, result.Status);
        Assert.Equal("The image must be 5 MB or smaller.", result.ErrorMessage);
        Assert.False(repository.SavedChanges);
    }

    [Fact]
    public async Task UploadImage_WhenValid_StoresImageAndUpdatesImageUrl()
    {
        await using var dbScope = await CreateSqliteContextAsync();
        var listing = await SeedListingAsync(dbScope.Context, OwnerId);
        var repository = new FakeArtworkListingRepository { ExistingListing = listing };
        var service = new ArtworkListingService(repository, new FakeArtworkImageService(), dbScope.Context);
        var file = new FormFile(Stream.Null, 0, 0, "image", "portrait.jpg");

        var result = await service.UploadImageAsync(listing.Id, file, OwnerId);

        Assert.Equal(ServiceStatus.Success, result.Status);
        Assert.NotNull(repository.StoredImage);
        Assert.Equal(listing.Id, repository.StoredImage!.ArtworkListingId);
        Assert.StartsWith($"/api/artworklistings/{listing.Id}/image?v=", listing.ImageUrl);
        Assert.True(repository.SavedChanges);
    }

    [Fact]
    public async Task UploadImage_WhenListingIsDeletedDuringValidation_ReturnsNotFound()
    {
        await using var dbScope = await CreateSqliteContextAsync();
        var listing = await SeedListingAsync(dbScope.Context, OwnerId);
        var repository = new FakeArtworkListingRepository { ExistingListing = listing };
        var images = new FakeArtworkImageService
        {
            OnReadAsync = () => dbScope.Context.Database.ExecuteSqlInterpolatedAsync(
                $"DELETE FROM ArtworkListings WHERE Id = {listing.Id}")
        };
        var service = new ArtworkListingService(repository, images, dbScope.Context);
        var file = new FormFile(Stream.Null, 0, 0, "image", "portrait.jpg");

        var result = await service.UploadImageAsync(listing.Id, file, OwnerId);

        Assert.Equal(ServiceStatus.NotFound, result.Status);
        Assert.Null(repository.StoredImage);
        Assert.False(repository.SavedChanges);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(OtherUserId)]
    public async Task UploadImage_WhenOwnershipChangesDuringValidation_ReturnsForbidden(int? newOwnerId)
    {
        await using var dbScope = await CreateSqliteContextAsync();
        var listing = await SeedListingAsync(dbScope.Context, OwnerId);
        var repository = new FakeArtworkListingRepository { ExistingListing = listing };
        var images = new FakeArtworkImageService
        {
            OnReadAsync = () => dbScope.Context.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE ArtworkListings SET UserId = {newOwnerId} WHERE Id = {listing.Id}")
        };
        var service = new ArtworkListingService(repository, images, dbScope.Context);
        var file = new FormFile(Stream.Null, 0, 0, "image", "portrait.jpg");

        var result = await service.UploadImageAsync(listing.Id, file, OwnerId);

        Assert.Equal(ServiceStatus.Forbidden, result.Status);
        Assert.Null(repository.StoredImage);
        Assert.False(repository.SavedChanges);
    }

    [Fact]
    public async Task DeleteImage_WhenListingDoesNotExist_ReturnsNotFound()
    {
        await using var dbScope = await CreateSqliteContextAsync();
        var repository = new FakeArtworkListingRepository();
        var service = new ArtworkListingService(repository, new FakeArtworkImageService(), dbScope.Context);

        var result = await service.DeleteImageAsync(id: 99, userId: OwnerId);

        Assert.Equal(ServiceStatus.NotFound, result.Status);
        Assert.False(repository.RemovedImage);
        Assert.False(repository.SavedChanges);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(OtherUserId)]
    public async Task DeleteImage_WhenCallerIsNotOwnerOrListingIsOwnerless_ReturnsForbidden(int? listingOwnerId)
    {
        await using var dbScope = await CreateSqliteContextAsync();
        var repository = new FakeArtworkListingRepository
        {
            ExistingListing = NewListing(id: 5, userId: listingOwnerId)
        };
        var service = new ArtworkListingService(repository, new FakeArtworkImageService(), dbScope.Context);

        var result = await service.DeleteImageAsync(id: 5, userId: OwnerId);

        Assert.Equal(ServiceStatus.Forbidden, result.Status);
        Assert.False(repository.RemovedImage);
        Assert.False(repository.SavedChanges);
    }

    [Fact]
    public async Task DeleteImage_WhenOwner_RemovesImageClearsUrlAndSaves()
    {
        await using var dbScope = await CreateSqliteContextAsync();
        var existing = NewListing(id: 5);
        existing.ImageUrl = "/api/artworklistings/5/image?v=123";
        var repository = new FakeArtworkListingRepository { ExistingListing = existing };
        var service = new ArtworkListingService(repository, new FakeArtworkImageService(), dbScope.Context);

        var result = await service.DeleteImageAsync(id: 5, userId: OwnerId);

        Assert.Equal(ServiceStatus.Success, result.Status);
        Assert.True(repository.RemovedImage);
        Assert.Null(existing.ImageUrl);
        Assert.True(repository.SavedChanges);
    }

    private static ArtworkListing NewListing(
        int id = 5,
        int? userId = OwnerId,
        string title = "Sunset",
        decimal price = 50m,
        ArtworkListingStatus status = ArtworkListingStatus.Available,
        bool localPickupAvailable = false) => new()
        {
            Id = id,
            UserId = userId,
            Title = title,
            Description = "Original description",
            CreatorName = "Alice",
            Price = price,
            Category = ArtworkCategory.Painting,
            Status = status,
            LocalPickupAvailable = localPickupAvailable
        };

    private static ArtworkListingWriteRequest ValidUpdateRequest() => new()
    {
        Title = "Updated Title",
        Description = "Updated Description",
        CreatorName = "Alice",
        Price = 50m,
        Category = ArtworkCategory.Painting
    };

    private static async Task<SqliteContextScope> CreateSqliteContextAsync()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<ArtistoDbContext>()
            .UseSqlite(connection)
            .Options;
        var context = new ArtistoDbContext(options);
        await context.Database.EnsureCreatedAsync();

        context.Users.AddRange(
            new User { Id = OwnerId, Username = "owner", Password = "p", DisplayName = "Owner", City = "Vilnius" },
            new User { Id = OtherUserId, Username = "other", Password = "p", DisplayName = "Other", City = "Kaunas" });
        await context.SaveChangesAsync();

        return new SqliteContextScope(connection, context);
    }

    private static async Task<ArtworkListing> SeedListingAsync(ArtistoDbContext context, int ownerId)
    {
        var listing = new ArtworkListing
        {
            Title = "Portrait",
            Description = "Oil",
            CreatorName = "Owner",
            Price = 100m,
            Category = ArtworkCategory.Painting,
            UserId = ownerId
        };
        context.ArtworkListings.Add(listing);
        await context.SaveChangesAsync();
        return listing;
    }

    private sealed class SqliteContextScope(SqliteConnection connection, ArtistoDbContext context) : IAsyncDisposable
    {
        public ArtistoDbContext Context { get; } = context;

        public async ValueTask DisposeAsync()
        {
            await Context.DisposeAsync();
            await connection.DisposeAsync();
        }
    }

    private sealed class FakeArtworkListingRepository : IArtworkListingRepository
    {
        public List<ArtworkListing> Listings { get; init; } = new();
        public ArtworkListing? ExistingListing { get; init; }
        public ArtworkImage? StoredImage { get; set; }
        public bool UserExists { get; init; } = true;
        public bool RemoveResult { get; init; } = true;
        public Exception? SaveException { get; init; }
        public ArtworkListing? AddedListing { get; private set; }
        public bool RemovedListing { get; private set; }
        public bool RemovedImage { get; private set; }
        public bool SavedChanges { get; private set; }
        public string? LastSearch { get; private set; }
        public ArtworkCategory? LastCategory { get; private set; }
        public decimal? LastMaxPrice { get; private set; }

        public Task<List<ArtworkListing>> GetAllAsync(
            string? search = null,
            ArtworkCategory? category = null,
            decimal? maxPrice = null)
        {
            LastSearch = search;
            LastCategory = category;
            LastMaxPrice = maxPrice;
            return Task.FromResult(Listings);
        }

        public Task<ArtworkListing?> GetByIdAsync(int id) =>
            Task.FromResult(ExistingListing?.Id == id ? ExistingListing : null);

        public Task<ArtworkImage?> GetImageAsync(int id) =>
            Task.FromResult(StoredImage?.ArtworkListingId == id ? StoredImage : null);

        public Task SetImageAsync(ArtworkImage image)
        {
            StoredImage = image;
            return Task.CompletedTask;
        }

        public Task RemoveImageAsync(int id)
        {
            RemovedImage = true;
            return Task.CompletedTask;
        }

        public Task<bool> UserExistsAsync(int userId) =>
            Task.FromResult(UserExists);

        public Task AddAsync(ArtworkListing listing)
        {
            AddedListing = listing;
            return Task.CompletedTask;
        }

        public Task<bool> RemoveAsync(int id, int? ownerId, CancellationToken token = default)
        {
            RemovedListing = true;
            return Task.FromResult(RemoveResult);
        }

        public Task SaveChangesAsync()
        {
            if (SaveException is not null)
            {
                throw SaveException;
            }

            SavedChanges = true;
            return Task.CompletedTask;
        }
    }

    private sealed class FakeArtworkImageService : IArtworkImageService
    {
        public Exception? ExceptionToThrow { get; init; }
        public Func<Task>? OnReadAsync { get; init; }

        public async Task<ArtworkImage> ReadAsync(
            int listingId,
            IFormFile image,
            CancellationToken cancellationToken = default)
        {
            if (ExceptionToThrow is not null)
            {
                throw ExceptionToThrow;
            }

            if (OnReadAsync is not null)
            {
                await OnReadAsync();
            }

            return new ArtworkImage
            {
                ArtworkListingId = listingId,
                ContentType = "image/jpeg",
                Content = [1, 2, 3]
            };
        }
    }
}
