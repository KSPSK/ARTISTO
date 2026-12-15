using ARTISTO.Data;
using ARTISTO.Models;
using ARTISTO.Services;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace ARTISTO.Tests;

public class OrderServicesUnitTests
{
    private const int BuyerId = 1;
    private const int SellerId = 2;
    private const int OutsiderId = 3;
    private const int OrderId = 7;

    [Fact]
    public async Task ConfirmHandover_WhenOrderDoesNotExist_ReturnsNotFound()
    {
        var (service, repository, notifications) = CreateLifecycle(order: null);

        var result = await service.ConfirmHandoverAsync(OrderId, SellerId);

        Assert.Equal(ServiceStatus.NotFound, result.Status);
        Assert.Empty(notifications.Sent);
        Assert.Equal(0, repository.SaveCount);
    }

    [Fact]
    public async Task ConfirmHandover_ByBuyer_ReturnsForbidden()
    {
        var (service, repository, _) = CreateLifecycle(NewOrder());

        var result = await service.ConfirmHandoverAsync(OrderId, BuyerId);

        Assert.Equal(ServiceStatus.Forbidden, result.Status);
        Assert.Equal(OrderStatus.Pending, repository.Order!.Status);
    }

    [Fact]
    public async Task ConfirmHandover_ForOrderThatIsNotPending_ReturnsBadRequest()
    {
        var (service, repository, _) = CreateLifecycle(NewOrder(OrderStatus.HandedOver));

        var result = await service.ConfirmHandoverAsync(OrderId, SellerId);

        Assert.Equal(ServiceStatus.BadRequest, result.Status);
        Assert.Equal(0, repository.SaveCount);
    }

    [Fact]
    public async Task ConfirmHandover_BySeller_MarksOrderHandedOverAndNotifiesBuyer()
    {
        var (service, repository, notifications) = CreateLifecycle(NewOrder());

        var result = await service.ConfirmHandoverAsync(OrderId, SellerId);

        Assert.Equal(ServiceStatus.Success, result.Status);
        Assert.Equal(OrderStatus.HandedOver, result.Value!.Status);
        Assert.NotNull(result.Value.HandedOverAtUtc);
        Assert.Equal(1, repository.SaveCount);
        var notification = Assert.Single(notifications.Sent);
        Assert.Equal(BuyerId, notification.UserId);
        Assert.Equal(NotificationType.OrderHandedOver, notification.Type);
        Assert.Equal("/orders/7", notification.Link);
    }

    [Fact]
    public async Task ConfirmHandover_WhenOrderChangedAtTheSameTime_ReturnsConflict()
    {
        var (service, repository, _) = CreateLifecycle(NewOrder());
        repository.SaveException = new DbUpdateConcurrencyException("The order was changed.");

        var result = await service.ConfirmHandoverAsync(OrderId, SellerId);

        Assert.Equal(ServiceStatus.Conflict, result.Status);
    }

        [Fact]
    public async Task ConfirmReceipt_BySeller_ReturnsForbidden()
    {
        var (service, _, _) = CreateLifecycle(NewOrder(OrderStatus.HandedOver));

        var result = await service.ConfirmReceiptAsync(OrderId, SellerId);

        Assert.Equal(ServiceStatus.Forbidden, result.Status);
    }

    [Fact]
    public async Task ConfirmReceipt_BeforeHandover_ReturnsBadRequest()
    {
        var (service, repository, _) = CreateLifecycle(NewOrder());

        var result = await service.ConfirmReceiptAsync(OrderId, BuyerId);

        Assert.Equal(ServiceStatus.BadRequest, result.Status);
        Assert.Equal(OrderStatus.Pending, repository.Order!.Status);
    }

    [Fact]
    public async Task ConfirmReceipt_ByBuyer_CompletesOrderSellsListingAndNotifiesSeller()
    {
        var (service, repository, notifications) = CreateLifecycle(NewOrder(OrderStatus.HandedOver));

        var result = await service.ConfirmReceiptAsync(OrderId, BuyerId);

        Assert.Equal(ServiceStatus.Success, result.Status);
        Assert.Equal(OrderStatus.Completed, result.Value!.Status);
        Assert.NotNull(result.Value.CompletedAtUtc);
        Assert.Equal(ArtworkListingStatus.Sold, repository.Order!.ArtworkListing!.Status);
        var notification = Assert.Single(notifications.Sent);
        Assert.Equal(SellerId, notification.UserId);
        Assert.Equal(NotificationType.OrderCompleted, notification.Type);
        Assert.Contains("Ona", notification.Message);
    }

    [Fact]
    public async Task ConfirmReceipt_WhenOrderChangedAtTheSameTime_ReturnsConflict()
    {
        var (service, repository, _) = CreateLifecycle(NewOrder(OrderStatus.HandedOver));
        repository.SaveException = new DbUpdateConcurrencyException("The order was changed.");

        var result = await service.ConfirmReceiptAsync(OrderId, BuyerId);

        Assert.Equal(ServiceStatus.Conflict, result.Status);
    }

    [Fact]
    public async Task CancelOrder_ByUserOutsideTheOrder_ReturnsForbidden()
    {
        var (service, repository, _) = CreateLifecycle(NewOrder());

        var result = await service.CancelOrderAsync(OrderId, new CancelOrderRequest(), OutsiderId);

        Assert.Equal(ServiceStatus.Forbidden, result.Status);
        Assert.Equal(OrderStatus.Pending, repository.Order!.Status);
    }

    [Fact]
    public async Task CancelOrder_AfterHandover_ReturnsBadRequest()
    {
        var (service, _, _) = CreateLifecycle(NewOrder(OrderStatus.HandedOver));

        var result = await service.CancelOrderAsync(OrderId, new CancelOrderRequest(), BuyerId);

        Assert.Equal(ServiceStatus.BadRequest, result.Status);
    }

    [Fact]
    public async Task CancelOrder_BySeller_TrimsReasonReleasesListingAndNotifiesBuyer()
    {
        var (service, repository, notifications) = CreateLifecycle(NewOrder());

        var result = await service.CancelOrderAsync(
            OrderId, new CancelOrderRequest { Reason = "  Sold elsewhere  " }, SellerId);

        Assert.Equal(ServiceStatus.Success, result.Status);
        Assert.Equal(OrderStatus.Cancelled, result.Value!.Status);
        Assert.Equal("Sold elsewhere", result.Value.CancellationReason);
        Assert.Equal(ArtworkListingStatus.Available, repository.Order!.ArtworkListing!.Status);
        var notification = Assert.Single(notifications.Sent);
        Assert.Equal(BuyerId, notification.UserId);
        Assert.Equal(NotificationType.OrderCancelled, notification.Type);
    }

    [Fact]
    public async Task CancelOrder_ByBuyerWithoutReason_StoresNoReasonAndNotifiesSeller()
    {
        var (service, _, notifications) = CreateLifecycle(NewOrder());

        var result = await service.CancelOrderAsync(OrderId, request: null, BuyerId);

        Assert.Equal(ServiceStatus.Success, result.Status);
        Assert.Null(result.Value!.CancellationReason);
        Assert.Equal(SellerId, Assert.Single(notifications.Sent).UserId);
    }

        [Fact]
    public async Task GetMyOrders_WithUnknownRole_ReturnsBadRequest()
    {
        var repository = new FakeOrderRepository();
        var service = new OrderQueries(repository);

        var result = await service.GetMyOrdersAsync(BuyerId, "owner");

        Assert.Equal(ServiceStatus.BadRequest, result.Status);
        Assert.False(repository.ListedOrders);
    }

    [Fact]
    public async Task GetMyOrders_WithRoleInAnyCase_PassesTrimmedRole()
    {
        var repository = new FakeOrderRepository { Order = NewOrder() };
        var service = new OrderQueries(repository);

        var result = await service.GetMyOrdersAsync(SellerId, "  Seller ");

        Assert.Equal(ServiceStatus.Success, result.Status);
        Assert.Equal("Seller", repository.ListedRole);
        Assert.Equal("Sunset over Vilnius", Assert.Single(result.Value!).ArtworkTitle);
    }

    [Fact]
    public async Task GetOrderById_ForUserOutsideTheOrder_ReturnsForbidden()
    {
        var service = new OrderQueries(new FakeOrderRepository { Order = NewOrder() });

        var result = await service.GetByIdAsync(OrderId, OutsiderId);

        Assert.Equal(ServiceStatus.Forbidden, result.Status);
    }

    [Fact]
    public async Task GetOrderById_WhenOrderDoesNotExist_ReturnsNotFound()
    {
        var service = new OrderQueries(new FakeOrderRepository());

        var result = await service.GetByIdAsync(OrderId, BuyerId);

        Assert.Equal(ServiceStatus.NotFound, result.Status);
    }

    private static (OrderLifecycleService Service, FakeOrderRepository Repository, RecordingNotificationService Notifications)
        CreateLifecycle(Order? order)
    {
        var repository = new FakeOrderRepository { Order = order };
        var notifications = new RecordingNotificationService();
        var service = new OrderLifecycleService(repository, notifications, new ArtistoMetrics());
        return (service, repository, notifications);
    }

    private static Order NewOrder(OrderStatus status = OrderStatus.Pending) => new()
    {
        Id = OrderId,
        ArtworkListingId = 3,
        ArtworkListing = new ArtworkListing
        {
            Id = 3,
            Title = "Sunset over Vilnius",
            Status = status == OrderStatus.Completed ? ArtworkListingStatus.Sold : ArtworkListingStatus.Reserved
        },
        BuyerId = BuyerId,
        Buyer = new User { Id = BuyerId, DisplayName = "Ona", City = "Vilnius" },
        SellerId = SellerId,
        Seller = new User { Id = SellerId, DisplayName = "Geronimo", City = "Kaunas" },
        Price = 120m,
        Status = status
    };

    private sealed class FakeOrderRepository : IOrderRepository
    {
        public Order? Order { get; init; }
        public Exception? SaveException { get; set; }
        public int SaveCount { get; private set; }
        public bool ListedOrders { get; private set; }
        public string? ListedRole { get; private set; }

        public Task<List<Order>> GetOrdersForUserAsync(int userId, string? role = null)
        {
            ListedOrders = true;
            ListedRole = role;
            return Task.FromResult(Order is null ? new List<Order>() : new List<Order> { Order });
        }

        public Task<int> CountCompletedSalesAsync(int sellerId) => Task.FromResult(0);

        public Task<Order?> GetByIdAsync(int id) =>
            Task.FromResult(Order?.Id == id ? Order : null);

        public Task<ArtworkListing?> GetListingWithUserAsync(int listingId) =>
            Task.FromResult<ArtworkListing?>(null);

        public Task<User?> GetUserByIdAsync(int userId) => Task.FromResult<User?>(null);

        public Task<bool> UserExistsAsync(int userId) => Task.FromResult(false);

        public Task AddAsync(Order order) => Task.CompletedTask;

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
