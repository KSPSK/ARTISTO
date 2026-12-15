using ARTISTO.Data;
using ARTISTO.Models;
using ARTISTO.Services;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace ARTISTO.Tests;

public class DisputeServiceUnitTests
{
    private const int BuyerId = 1;
    private const int SellerId = 2;
    private const int OutsiderId = 3;
    private const int AdminId = 9;
    private const int OrderId = 7;

    [Fact]
    public async Task CreateDispute_WhenReporterDoesNotExist_ReturnsUnauthorized()
    {
        var repository = new FakeDisputeRepository { Order = NewOrder() };
        var service = new DisputeService(repository);

        var result = await service.CreateDisputeAsync(OrderId, Report("Broken frame"), reporterId: 404);

        Assert.Equal(ServiceStatus.Unauthorized, result.Status);
        Assert.Null(repository.AddedDispute);
    }

    [Theory]
    [InlineData("   ")]
    [InlineData(null)]
    public async Task CreateDispute_WithoutReason_ReturnsBadRequest(string? reason)
    {
        var repository = new FakeDisputeRepository { Order = NewOrder() };
        var service = new DisputeService(repository);

        var result = await service.CreateDisputeAsync(OrderId, Report(reason!), BuyerId);

        Assert.Equal(ServiceStatus.BadRequest, result.Status);
        Assert.Null(repository.AddedDispute);
    }

    [Fact]
    public async Task CreateDispute_WithReasonOver1000Characters_ReturnsBadRequest()
    {
        var repository = new FakeDisputeRepository { Order = NewOrder() };
        var service = new DisputeService(repository);

        var result = await service.CreateDisputeAsync(OrderId, Report(new string('x', 1001)), BuyerId);

        Assert.Equal(ServiceStatus.BadRequest, result.Status);
    }

    [Fact]
    public async Task CreateDispute_WhenOrderDoesNotExist_ReturnsNotFound()
    {
        var repository = new FakeDisputeRepository();
        var service = new DisputeService(repository);

        var result = await service.CreateDisputeAsync(OrderId, Report("Broken frame"), BuyerId);

        Assert.Equal(ServiceStatus.NotFound, result.Status);
    }

    [Fact]
    public async Task CreateDispute_ByUserOutsideTheOrder_ReturnsForbidden()
    {
        var repository = new FakeDisputeRepository { Order = NewOrder() };
        var service = new DisputeService(repository);

        var result = await service.CreateDisputeAsync(OrderId, Report("Broken frame"), OutsiderId);

        Assert.Equal(ServiceStatus.Forbidden, result.Status);
        Assert.Null(repository.AddedDispute);
    }

    [Fact]
    public async Task CreateDispute_ForCancelledOrder_ReturnsBadRequest()
    {
        var repository = new FakeDisputeRepository { Order = NewOrder(OrderStatus.Cancelled) };
        var service = new DisputeService(repository);

        var result = await service.CreateDisputeAsync(OrderId, Report("Broken frame"), BuyerId);

        Assert.Equal(ServiceStatus.BadRequest, result.Status);
        Assert.Null(repository.AddedDispute);
    }

    [Fact]
    public async Task CreateDispute_WhenOrderAlreadyHasDispute_ReturnsConflict()
    {
        var repository = new FakeDisputeRepository { Order = NewOrder() };
        repository.Dispute = NewDispute(repository.Order!);
        var service = new DisputeService(repository);

        var result = await service.CreateDisputeAsync(OrderId, Report("Broken frame"), SellerId);

        Assert.Equal(ServiceStatus.Conflict, result.Status);
        Assert.Null(repository.AddedDispute);
    }

    [Fact]
    public async Task CreateDispute_BySeller_SavesTrimmedReasonAsOpenDispute()
    {
        var repository = new FakeDisputeRepository { Order = NewOrder() };
        var service = new DisputeService(repository);

        var result = await service.CreateDisputeAsync(OrderId, Report("  The buyer did not come.  "), SellerId);

        Assert.Equal(ServiceStatus.Success, result.Status);
        Assert.NotNull(repository.AddedDispute);
        Assert.Equal(1, repository.SaveCount);
        var dispute = result.Value!;
        Assert.Equal(OrderId, dispute.OrderId);
        Assert.Equal("Sunset over Vilnius", dispute.ArtworkTitle);
        Assert.Equal(BuyerId, dispute.BuyerId);
        Assert.Equal(SellerId, dispute.SellerId);
        Assert.Equal(SellerId, dispute.ReporterId);
        Assert.Equal("Geronimo", dispute.ReporterDisplayName);
        Assert.Equal("The buyer did not come.", dispute.Reason);
        Assert.Equal(DisputeStatus.Open, dispute.Status);
        Assert.Null(dispute.Resolution);
    }

    [Fact]
    public async Task CreateDispute_WhenParallelReportIsSavedFirst_ReturnsConflict()
    {
        var repository = new FakeDisputeRepository
        {
            Order = NewOrder(),
            SaveException = new DbUpdateException("Duplicate dispute for the order.")
        };
        var service = new DisputeService(repository);

        var result = await service.CreateDisputeAsync(OrderId, Report("Broken frame"), BuyerId);

        Assert.Equal(ServiceStatus.Conflict, result.Status);
    }

        [Fact]
    public async Task GetByOrderId_WhenUserDoesNotExist_ReturnsUnauthorized()
    {
        var repository = new FakeDisputeRepository { Order = NewOrder() };
        var service = new DisputeService(repository);

        var result = await service.GetByOrderIdAsync(OrderId, userId: 404);

        Assert.Equal(ServiceStatus.Unauthorized, result.Status);
    }

    [Fact]
    public async Task GetByOrderId_WhenOrderDoesNotExist_ReturnsNotFound()
    {
        var repository = new FakeDisputeRepository();
        var service = new DisputeService(repository);

        var result = await service.GetByOrderIdAsync(OrderId, BuyerId);

        Assert.Equal(ServiceStatus.NotFound, result.Status);
    }

    [Fact]
    public async Task GetByOrderId_ForUserOutsideTheOrder_ReturnsForbidden()
    {
        var repository = new FakeDisputeRepository { Order = NewOrder() };
        repository.Dispute = NewDispute(repository.Order!);
        var service = new DisputeService(repository);

        var result = await service.GetByOrderIdAsync(OrderId, OutsiderId);

        Assert.Equal(ServiceStatus.Forbidden, result.Status);
    }

    [Fact]
    public async Task GetByOrderId_ForAdminOutsideTheOrder_ReturnsDispute()
    {
        var repository = new FakeDisputeRepository { Order = NewOrder() };
        repository.Dispute = NewDispute(repository.Order!);
        var service = new DisputeService(repository);

        var result = await service.GetByOrderIdAsync(OrderId, AdminId);

        Assert.Equal(ServiceStatus.Success, result.Status);
        Assert.Equal("The frame arrived broken.", result.Value!.Reason);
        Assert.Equal("Ona", result.Value.ReporterDisplayName);
    }

    [Fact]
    public async Task GetByOrderId_WhenOrderHasNoDispute_ReturnsNotFound()
    {
        var repository = new FakeDisputeRepository { Order = NewOrder() };
        var service = new DisputeService(repository);

        var result = await service.GetByOrderIdAsync(OrderId, SellerId);

        Assert.Equal(ServiceStatus.NotFound, result.Status);
    }

    [Fact]
    public async Task GetAll_ForUserWhoIsNotAdmin_ReturnsForbidden()
    {
        var repository = new FakeDisputeRepository();
        var service = new DisputeService(repository);

        var result = await service.GetAllAsync("Open", BuyerId);

        Assert.Equal(ServiceStatus.Forbidden, result.Status);
        Assert.False(repository.ListedAll);
    }

    [Theory]
    [InlineData("Closed")]
    [InlineData("1")]
    public async Task GetAll_WithUnknownStatus_ReturnsBadRequest(string status)
    {
        var repository = new FakeDisputeRepository();
        var service = new DisputeService(repository);

        var result = await service.GetAllAsync(status, AdminId);

        Assert.Equal(ServiceStatus.BadRequest, result.Status);
        Assert.False(repository.ListedAll);
    }

    [Fact]
    public async Task GetAll_WithStatusInAnyCase_FiltersByThatStatus()
    {
        var repository = new FakeDisputeRepository { Order = NewOrder() };
        repository.Dispute = NewDispute(repository.Order!);
        var service = new DisputeService(repository);

        var result = await service.GetAllAsync(" resolved ", AdminId);

        Assert.Equal(ServiceStatus.Success, result.Status);
        Assert.Equal(DisputeStatus.Resolved, repository.ListedStatus);
        Assert.Single(result.Value!);
    }

    [Fact]
    public async Task GetAll_WithoutStatus_ListsEveryDispute()
    {
        var repository = new FakeDisputeRepository();
        var service = new DisputeService(repository);

        var result = await service.GetAllAsync(null, AdminId);

        Assert.Equal(ServiceStatus.Success, result.Status);
        Assert.True(repository.ListedAll);
        Assert.Null(repository.ListedStatus);
    }

        [Fact]
    public async Task ResolveDispute_ByUserWhoIsNotAdmin_ReturnsForbidden()
    {
        var repository = new FakeDisputeRepository { Order = NewOrder() };
        repository.Dispute = NewDispute(repository.Order!);
        var service = new DisputeService(repository);

        var result = await service.ResolveDisputeAsync(3, Decision("Refund"), OutsiderId);

        Assert.Equal(ServiceStatus.Forbidden, result.Status);
        Assert.Equal(DisputeStatus.Open, repository.Dispute.Status);
    }

    [Fact]
    public async Task ResolveDispute_WithBlankResolution_ReturnsBadRequest()
    {
        var repository = new FakeDisputeRepository { Order = NewOrder() };
        repository.Dispute = NewDispute(repository.Order!);
        var service = new DisputeService(repository);

        var result = await service.ResolveDisputeAsync(3, Decision("   "), AdminId);

        Assert.Equal(ServiceStatus.BadRequest, result.Status);
    }

    [Fact]
    public async Task ResolveDispute_WhenDisputeDoesNotExist_ReturnsNotFound()
    {
        var repository = new FakeDisputeRepository();
        var service = new DisputeService(repository);

        var result = await service.ResolveDisputeAsync(3, Decision("Refund"), AdminId);

        Assert.Equal(ServiceStatus.NotFound, result.Status);
    }

    [Fact]
    public async Task ResolveDispute_ByAdminWhoIsPartOfTheOrder_ReturnsForbidden()
    {
        var repository = new FakeDisputeRepository { Order = NewOrder() };
        repository.Dispute = NewDispute(repository.Order!);
        repository.Users[SellerId].IsAdmin = true;
        var service = new DisputeService(repository);

        var result = await service.ResolveDisputeAsync(3, Decision("Refund"), SellerId);

        Assert.Equal(ServiceStatus.Forbidden, result.Status);
        Assert.Equal(DisputeStatus.Open, repository.Dispute.Status);
    }

    [Fact]
    public async Task ResolveDispute_WhenAlreadyResolved_ReturnsConflict()
    {
        var repository = new FakeDisputeRepository { Order = NewOrder() };
        repository.Dispute = NewDispute(repository.Order!);
        repository.Dispute.Status = DisputeStatus.Resolved;
        var service = new DisputeService(repository);

        var result = await service.ResolveDisputeAsync(3, Decision("Refund"), AdminId);

        Assert.Equal(ServiceStatus.Conflict, result.Status);
        Assert.Equal(0, repository.SaveCount);
    }

    [Fact]
    public async Task ResolveDispute_ByAdmin_SavesTrimmedDecisionAndWhoMadeIt()
    {
        var repository = new FakeDisputeRepository { Order = NewOrder() };
        repository.Dispute = NewDispute(repository.Order!);
        var service = new DisputeService(repository);

        var result = await service.ResolveDisputeAsync(3, Decision("  Refund agreed.  "), AdminId);

        Assert.Equal(ServiceStatus.Success, result.Status);
        Assert.Equal(1, repository.SaveCount);
        var dispute = result.Value!;
        Assert.Equal(DisputeStatus.Resolved, dispute.Status);
        Assert.Equal("Refund agreed.", dispute.Resolution);
        Assert.Equal(AdminId, dispute.ResolvedByAdminId);
        Assert.Equal("Admin", dispute.ResolvedByAdminDisplayName);
        Assert.NotNull(dispute.ResolvedAtUtc);
    }

    [Fact]
    public async Task ResolveDispute_WhenAnotherAdminSavedFirst_ReturnsConflict()
    {
        var repository = new FakeDisputeRepository
        {
            Order = NewOrder(),
            SaveException = new DbUpdateConcurrencyException("The dispute was changed.")
        };
        repository.Dispute = NewDispute(repository.Order!);
        var service = new DisputeService(repository);

        var result = await service.ResolveDisputeAsync(3, Decision("Refund"), AdminId);

        Assert.Equal(ServiceStatus.Conflict, result.Status);
    }

        private static CreateDisputeRequest Report(string reason) => new() { Reason = reason };

    private static ResolveDisputeRequest Decision(string resolution) => new() { Resolution = resolution };

    private static Order NewOrder(OrderStatus status = OrderStatus.Pending) => new()
    {
        Id = OrderId,
        ArtworkListingId = 3,
        ArtworkListing = new ArtworkListing { Id = 3, Title = "Sunset over Vilnius" },
        BuyerId = BuyerId,
        SellerId = SellerId,
        Price = 120m,
        Status = status
    };

    private static Dispute NewDispute(Order order) => new()
    {
        Id = 3,
        OrderId = order.Id,
        Order = order,
        ReporterId = BuyerId,
        Reporter = new User { Id = BuyerId, DisplayName = "Ona" },
        Reason = "The frame arrived broken.",
        Status = DisputeStatus.Open
    };

    private sealed class FakeDisputeRepository : IDisputeRepository
    {
        public Dictionary<int, User> Users { get; } = new()
        {
            [BuyerId] = new User { Id = BuyerId, Username = "ona", DisplayName = "Ona", City = "Vilnius" },
            [SellerId] = new User { Id = SellerId, Username = "geronimo", DisplayName = "Geronimo", City = "Kaunas" },
            [OutsiderId] = new User { Id = OutsiderId, Username = "rasa", DisplayName = "Rasa", City = "Klaipeda" },
            [AdminId] = new User { Id = AdminId, Username = "admin", DisplayName = "Admin", City = "Vilnius", IsAdmin = true }
        };

        public Order? Order { get; set; }
        public Dispute? Dispute { get; set; }
        public Exception? SaveException { get; init; }
        public Dispute? AddedDispute { get; private set; }
        public int SaveCount { get; private set; }
        public bool ListedAll { get; private set; }
        public DisputeStatus? ListedStatus { get; private set; }

        public Task<User?> GetUserByIdAsync(int userId) =>
            Task.FromResult(Users.GetValueOrDefault(userId));

        public Task<Order?> GetOrderWithListingAsync(int orderId) =>
            Task.FromResult(Order?.Id == orderId ? Order : null);

        public Task<bool> ExistsForOrderAsync(int orderId) =>
            Task.FromResult(Dispute?.OrderId == orderId);

        public Task<Dispute?> GetByIdAsync(int id, bool track = false) =>
            Task.FromResult(Dispute?.Id == id ? Dispute : null);

        public Task<Dispute?> GetByOrderIdAsync(int orderId) =>
            Task.FromResult(Dispute?.OrderId == orderId ? Dispute : null);

        public Task<List<Dispute>> GetAllAsync(DisputeStatus? status)
        {
            ListedAll = true;
            ListedStatus = status;
            return Task.FromResult(Dispute is null ? new List<Dispute>() : new List<Dispute> { Dispute });
        }

        public Task AddAsync(Dispute dispute)
        {
            AddedDispute = dispute;
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync()
        {
            if (SaveException is not null)
            {
                throw SaveException;
            }

            SaveCount++;
            return Task.CompletedTask;
        }
    }
}