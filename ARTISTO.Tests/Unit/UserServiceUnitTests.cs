using ARTISTO.Data;
using ARTISTO.Models;
using ARTISTO.Services;
using Microsoft.AspNetCore.Identity;
using Xunit;

namespace ARTISTO.Tests;

public class UserServiceUnitTests
{
    [Fact]
    public async Task GetAll_ReturnsMappedUserResponses()
    {
        var repository = new FakeUserRepository
        {
            AllUsers =
            [
                new User
                {
                    Id = 1,
                    Username = "alice",
                    DisplayName = "Alice",
                    Description = "Painter",
                    City = "Vilnius",
                    IsAdmin = true
                },
                new User
                {
                    Id = 2,
                    Username = "bob",
                    DisplayName = "Bob",
                    Description = "Sculptor",
                    City = "Kaunas",
                    IsAdmin = false
                }
            ]
        };
        var service = new UserService(repository, new FakePasswordHasher());

        var result = await service.GetAllAsync();

        Assert.Equal(2, result.Count);
        Assert.Equal("alice", result[0].Username);
        Assert.Equal("Alice", result[0].DisplayName);
        Assert.Equal("Painter", result[0].Description);
        Assert.Equal("Vilnius", result[0].City);
        Assert.True(result[0].IsAdmin);
        Assert.Equal("bob", result[1].Username);
        Assert.False(result[1].IsAdmin);
    }

    [Fact]
    public async Task GetById_WhenUserDoesNotExist_ReturnsNull()
    {
        var repository = new FakeUserRepository();
        var service = new UserService(repository, new FakePasswordHasher());

        var result = await service.GetByIdAsync(id: 99);

        Assert.Null(result);
    }

    [Fact]
    public async Task GetById_WhenUserExists_ReturnsMappedResponse()
    {
        var repository = new FakeUserRepository
        {
            ExistingUser = new User
            {
                Id = 1,
                Username = "alice",
                DisplayName = "Alice",
                Description = "Painter",
                City = "Vilnius",
                IsAdmin = true
            }
        };
        var service = new UserService(repository, new FakePasswordHasher());

        var result = await service.GetByIdAsync(id: 1);

        Assert.NotNull(result);
        Assert.Equal(1, result!.Id);
        Assert.Equal("alice", result.Username);
        Assert.Equal("Alice", result.DisplayName);
        Assert.Equal("Painter", result.Description);
        Assert.Equal("Vilnius", result.City);
        Assert.True(result.IsAdmin);
    }

    [Fact]
    public async Task GetListings_WhenUserDoesNotExist_ReturnsNotFound()
    {
        var repository = new FakeUserRepository();
        var service = new UserService(repository, new FakePasswordHasher());

        var result = await service.GetListingsAsync(id: 99);

        Assert.Equal(ServiceStatus.NotFound, result.Status);
    }

    [Fact]
    public async Task GetListings_WhenUserExists_ReturnsUsersListings()
    {
        var expected = new List<ArtworkListing>
        {
            new() { Id = 10, Title = "Sunset", UserId = 1 }
        };
        var repository = new FakeUserRepository
        {
            ExistingUser = new User { Id = 1, Username = "alice", DisplayName = "Alice", City = "Vilnius" },
            UserListings = expected
        };
        var service = new UserService(repository, new FakePasswordHasher());

        var result = await service.GetListingsAsync(id: 1);

        Assert.Equal(ServiceStatus.Success, result.Status);
        Assert.Same(expected, result.Value);
    }

    [Fact]
    public async Task RegisterUser_WhenUsernameIsTaken_ReturnsBadRequest()
    {
        var repository = new FakeUserRepository { UsernameAlreadyExists = true };
        var service = new UserService(repository, new FakePasswordHasher());
        var request = new UserRegisterRequest
        {
            Username = "artist1",
            Password = "password123",
            DisplayName = "Artist One",
            City = "Vilnius"
        };

        var result = await service.RegisterAsync(request);

        Assert.Equal(ServiceStatus.BadRequest, result.Status);
        Assert.Null(repository.AddedUser);
    }

    [Fact]
    public async Task RegisterUser_WithValidInput_TrimsFieldsAndHashesPassword()
    {
        var repository = new FakeUserRepository();
        var service = new UserService(repository, new FakePasswordHasher());
        var request = new UserRegisterRequest
        {
            Username = "  alice  ",
            Password = "secret-password",
            DisplayName = "  Alice Art  ",
            Description = "  Oil painter  ",
            City = "  Vilnius  "
        };

        var result = await service.RegisterAsync(request);

        Assert.Equal(ServiceStatus.Success, result.Status);
        Assert.NotNull(repository.AddedUser);
        Assert.Equal("alice", repository.AddedUser!.Username);
        Assert.Equal("Alice Art", repository.AddedUser.DisplayName);
        Assert.Equal("Oil painter", repository.AddedUser.Description);
        Assert.Equal("Vilnius", repository.AddedUser.City);
        Assert.Equal("HASHED:secret-password", repository.AddedUser.Password);
    }

    [Fact]
    public async Task Authenticate_WhenUserDoesNotExist_ReturnsUnauthorized()
    {
        var repository = new FakeUserRepository();
        var service = new UserService(repository, new FakePasswordHasher());

        var result = await service.AuthenticateAsync(new UserLoginRequest { Username = "missing", Password = "secret" });

        Assert.Equal(ServiceStatus.Unauthorized, result.Status);
        Assert.False(repository.SavedChanges);
    }

    [Fact]
    public async Task Authenticate_WithWrongPassword_ReturnsUnauthorized()
    {
        var repository = new FakeUserRepository
        {
            ExistingUser = new User { Username = "alice", Password = "HASHED:secret", IsBlocked = false }
        };
        var service = new UserService(repository, new FakePasswordHasher());

        var result = await service.AuthenticateAsync(new UserLoginRequest { Username = "alice", Password = "wrong" });

        Assert.Equal(ServiceStatus.Unauthorized, result.Status);
        Assert.False(repository.SavedChanges);
    }

    [Fact]
    public async Task Authenticate_WhenPasswordNeedsRehash_UpdatesHashAndSavesChanges()
    {
        var user = new User { Id = 1, Username = "alice", Password = "LEGACY:secret", IsBlocked = false };
        var repository = new FakeUserRepository { ExistingUser = user };
        var service = new UserService(repository, new FakePasswordHasher { RequireRehash = true });

        var result = await service.AuthenticateAsync(new UserLoginRequest { Username = "alice", Password = "secret" });

        Assert.Equal(ServiceStatus.Success, result.Status);
        Assert.Same(user, result.Value);
        Assert.Equal("HASHED:secret", user.Password);
        Assert.True(repository.SavedChanges);
    }

    [Fact]
    public async Task UpdateUser_WhenCurrentUserDiffersFromTarget_ReturnsForbidden()
    {
        var repository = new FakeUserRepository
        {
            ExistingUser = new User { Id = 1, Username = "alice", DisplayName = "Alice", City = "Vilnius" }
        };
        var service = new UserService(repository, new FakePasswordHasher());
        var request = new UserUpdateRequest { DisplayName = "New Name", City = "Kaunas" };

        var result = await service.UpdateAsync(id: 1, request, currentUserId: 2);

        Assert.Equal(ServiceStatus.Forbidden, result.Status);
        Assert.False(repository.SavedChanges);
    }

    [Fact]
    public async Task UpdateUser_WhenUserDoesNotExist_ReturnsNotFound()
    {
        var repository = new FakeUserRepository();
        var service = new UserService(repository, new FakePasswordHasher());
        var request = new UserUpdateRequest { DisplayName = "New Name", City = "Kaunas" };

        var result = await service.UpdateAsync(id: 1, request, currentUserId: 1);

        Assert.Equal(ServiceStatus.NotFound, result.Status);
        Assert.False(repository.SavedChanges);
    }

    [Fact]
    public async Task UpdateUser_WithValidInput_TrimsFieldsSavesAndReturnsUpdatedProfile()
    {
        var existing = new User
        {
            Id = 1,
            Username = "alice",
            DisplayName = "Old Name",
            Description = "Old Bio",
            City = "Vilnius"
        };
        var repository = new FakeUserRepository { ExistingUser = existing };
        var service = new UserService(repository, new FakePasswordHasher());
        var request = new UserUpdateRequest
        {
            DisplayName = "  Alice Updated  ",
            Description = "  Watercolor artist  ",
            City = "  Kaunas  "
        };

        var result = await service.UpdateAsync(id: 1, request, currentUserId: 1);

        Assert.Equal(ServiceStatus.Success, result.Status);
        Assert.True(repository.SavedChanges);
        Assert.Equal("Alice Updated", existing.DisplayName);
        Assert.Equal("Watercolor artist", existing.Description);
        Assert.Equal("Kaunas", existing.City);
        Assert.Equal("Alice Updated", result.Value!.DisplayName);
        Assert.Equal("Watercolor artist", result.Value.Description);
        Assert.Equal("Kaunas", result.Value.City);
    }

    [Theory]
    [InlineData(true, ServiceStatus.Unauthorized)]
    [InlineData(false, ServiceStatus.Success)]
    public async Task Valid_password_only_allows_active_accounts(bool blocked, ServiceStatus expected)
    {
        var repository = new FakeUserRepository
        {
            ExistingUser = new User { Username = "alice", Password = "HASHED:secret", IsBlocked = blocked }
        };
        var service = new UserService(repository, new FakePasswordHasher());
        var result = await service.AuthenticateAsync(new UserLoginRequest { Username = "alice", Password = "secret" });

        Assert.Equal(expected, result.Status);
    }

    private sealed class FakeUserRepository : IUserRepository
    {
        public List<User> AllUsers { get; init; } = new();
        public User? ExistingUser { get; init; }
        public List<ArtworkListing> UserListings { get; init; } = new();
        public bool UsernameAlreadyExists { get; init; }
        public User? AddedUser { get; private set; }
        public bool SavedChanges { get; private set; }

        public Task<List<User>> GetAllAsync() =>
            Task.FromResult(AllUsers);

        public Task<User?> GetByIdAsync(int id) =>
            Task.FromResult(ExistingUser?.Id == id ? ExistingUser : null);

        public Task<User?> GetByUsernameAsync(string username) =>
            Task.FromResult(ExistingUser?.Username == username ? ExistingUser : null);

        public Task<bool> ExistsAsync(int id) =>
            Task.FromResult(ExistingUser?.Id == id);

        public Task<bool> UsernameExistsAsync(string username) =>
            Task.FromResult(UsernameAlreadyExists);

        public Task<List<ArtworkListing>> GetListingsByUserIdAsync(int userId) =>
            Task.FromResult(UserListings);

        public Task AddAsync(User user)
        {
            AddedUser = user;
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync()
        {
            SavedChanges = true;
            return Task.CompletedTask;
        }
    }

    private sealed class FakePasswordHasher : IPasswordHasher<User>
    {
        public bool RequireRehash { get; init; }

        public string HashPassword(User user, string password) =>
            $"HASHED:{password}";

        public PasswordVerificationResult VerifyHashedPassword(
            User user,
            string hashedPassword,
            string providedPassword)
        {
            if (RequireRehash)
            {
                return PasswordVerificationResult.SuccessRehashNeeded;
            }

            return hashedPassword == $"HASHED:{providedPassword}"
                ? PasswordVerificationResult.Success
                : PasswordVerificationResult.Failed;
        }
    }
}
