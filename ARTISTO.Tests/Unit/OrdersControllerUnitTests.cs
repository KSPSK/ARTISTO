using System.Security.Claims;
using ARTISTO.Controllers;
using ARTISTO.Models;
using ARTISTO.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Xunit;

namespace ARTISTO.Tests;

public class OrdersControllerUnitTests
{
    private const int AuthenticatedUserId = 15;

    [Fact]
    public async Task GetMyOrders_WithoutUserClaim_ReturnsUnauthorizedWithoutCallingService()
    {
        var queries = new FakeOrderQueries();
        var controller = CreateController(queries: queries, userId: null);

        var response = await controller.GetMyOrders("buyer");

        var unauthorized = Assert.IsType<UnauthorizedObjectResult>(response.Result);
        var error = Assert.IsType<ApiErrorResponse>(unauthorized.Value);
        Assert.Contains("session is invalid", error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.False(queries.GetMyOrdersCalled);
    }

    [Fact]
    public async Task GetMyOrders_WhenAuthenticated_ForwardsUserIdAndRole()
    {
        var expected = new List<OrderResponse> { SampleOrder(id: 3) };
        var queries = new FakeOrderQueries
        {
            MyOrdersResult = ServiceResult<List<OrderResponse>>.Success(expected)
        };
        var controller = CreateController(queries: queries);

        var response = await controller.GetMyOrders("seller");

        var ok = Assert.IsType<OkObjectResult>(response.Result);
        Assert.Same(expected, ok.Value);
        Assert.Equal(AuthenticatedUserId, queries.LastUserId);
        Assert.Equal("seller", queries.LastRole);
    }

    [Fact]
    public async Task GetById_WithoutUserClaim_ReturnsUnauthorizedWithoutCallingService()
    {
        var queries = new FakeOrderQueries();
        var controller = CreateController(queries: queries, userId: null);

        var response = await controller.GetById(7);

        Assert.IsType<UnauthorizedObjectResult>(response.Result);
        Assert.False(queries.GetByIdCalled);
    }

    [Fact]
    public async Task GetById_WhenAuthenticated_ReturnsServiceResult()
    {
        var expected = SampleOrder(id: 7);
        var queries = new FakeOrderQueries
        {
            ByIdResult = ServiceResult<OrderResponse>.Success(expected)
        };
        var controller = CreateController(queries: queries);

        var response = await controller.GetById(7);

        var ok = Assert.IsType<OkObjectResult>(response.Result);
        Assert.Same(expected, ok.Value);
        Assert.Equal(7, queries.LastOrderId);
        Assert.Equal(AuthenticatedUserId, queries.LastUserId);
    }

    [Fact]
    public async Task Create_WithoutUserClaim_ReturnsUnauthorizedWithoutCallingService()
    {
        var placement = new FakeOrderPlacementService();
        var controller = CreateController(placement: placement, userId: null);

        var response = await controller.Create(new CreateOrderRequest { ArtworkListingId = 9 });

        var unauthorized = Assert.IsType<UnauthorizedObjectResult>(response.Result);
        var error = Assert.IsType<ApiErrorResponse>(unauthorized.Value);
        Assert.Contains("valid user account", error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.False(placement.CreateCalled);
    }

    [Fact]
    public async Task Create_WhenOrderSucceeds_ReturnsCreatedAtGetById()
    {
        var createdOrder = SampleOrder(id: 12);
        var request = new CreateOrderRequest { ArtworkListingId = 9, PickupNotes = "Afternoon" };
        var placement = new FakeOrderPlacementService
        {
            CreateResult = ServiceResult<OrderResponse>.Success(createdOrder)
        };
        var controller = CreateController(placement: placement);

        var response = await controller.Create(request);

        var created = Assert.IsType<CreatedAtActionResult>(response.Result);
        Assert.Equal(nameof(OrdersController.GetById), created.ActionName);
        Assert.Equal(12, created.RouteValues?["id"]);
        Assert.Same(createdOrder, created.Value);
        Assert.Same(request, placement.LastRequest);
        Assert.Equal(AuthenticatedUserId, placement.LastBuyerId);
    }

    [Fact]
    public async Task Create_WhenServiceReturnsConflict_Returns409WithoutCreatedAtAction()
    {
        var placement = new FakeOrderPlacementService
        {
            CreateResult = ServiceResult<OrderResponse>.Conflict("Artwork is already reserved.")
        };
        var controller = CreateController(placement: placement);

        var response = await controller.Create(new CreateOrderRequest { ArtworkListingId = 9 });

        var conflict = Assert.IsType<ConflictObjectResult>(response.Result);
        var error = Assert.IsType<ApiErrorResponse>(conflict.Value);
        Assert.Equal("Artwork is already reserved.", error.Message);
    }

    [Fact]
    public async Task ConfirmHandover_WithoutUserClaim_ReturnsUnauthorizedWithoutCallingService()
    {
        var lifecycle = new FakeOrderLifecycleService();
        var controller = CreateController(lifecycle: lifecycle, userId: null);

        var response = await controller.ConfirmHandover(4);

        Assert.IsType<UnauthorizedObjectResult>(response.Result);
        Assert.False(lifecycle.HandoverCalled);
    }

    [Fact]
    public async Task ConfirmHandover_WhenAuthenticated_ForwardsOrderAndUserId()
    {
        var updated = SampleOrder(id: 4);
        var lifecycle = new FakeOrderLifecycleService
        {
            HandoverResult = ServiceResult<OrderResponse>.Success(updated)
        };
        var controller = CreateController(lifecycle: lifecycle);

        var response = await controller.ConfirmHandover(4);

        var ok = Assert.IsType<OkObjectResult>(response.Result);
        Assert.Same(updated, ok.Value);
        Assert.Equal(4, lifecycle.LastOrderId);
        Assert.Equal(AuthenticatedUserId, lifecycle.LastUserId);
    }

    [Fact]
    public async Task ConfirmReceipt_WithoutUserClaim_ReturnsUnauthorizedWithoutCallingService()
    {
        var lifecycle = new FakeOrderLifecycleService();
        var controller = CreateController(lifecycle: lifecycle, userId: null);

        var response = await controller.ConfirmReceipt(4);

        Assert.IsType<UnauthorizedObjectResult>(response.Result);
        Assert.False(lifecycle.ReceiptCalled);
    }

    [Fact]
    public async Task ConfirmReceipt_WhenAuthenticated_ForwardsOrderAndUserId()
    {
        var updated = SampleOrder(id: 4);
        var lifecycle = new FakeOrderLifecycleService
        {
            ReceiptResult = ServiceResult<OrderResponse>.Success(updated)
        };
        var controller = CreateController(lifecycle: lifecycle);

        var response = await controller.ConfirmReceipt(4);

        var ok = Assert.IsType<OkObjectResult>(response.Result);
        Assert.Same(updated, ok.Value);
        Assert.Equal(4, lifecycle.LastOrderId);
        Assert.Equal(AuthenticatedUserId, lifecycle.LastUserId);
    }

    [Fact]
    public async Task Cancel_WithoutUserClaim_ReturnsUnauthorizedWithoutCallingService()
    {
        var lifecycle = new FakeOrderLifecycleService();
        var controller = CreateController(lifecycle: lifecycle, userId: null);

        var response = await controller.Cancel(4, new CancelOrderRequest { Reason = "Changed mind" });

        Assert.IsType<UnauthorizedObjectResult>(response.Result);
        Assert.False(lifecycle.CancelCalled);
    }

    [Fact]
    public async Task Cancel_WhenAuthenticated_ForwardsOrderRequestAndUserId()
    {
        var cancelled = SampleOrder(id: 4);
        var request = new CancelOrderRequest { Reason = "Changed mind" };
        var lifecycle = new FakeOrderLifecycleService
        {
            CancelResult = ServiceResult<OrderResponse>.Success(cancelled)
        };
        var controller = CreateController(lifecycle: lifecycle);

        var response = await controller.Cancel(4, request);

        var ok = Assert.IsType<OkObjectResult>(response.Result);
        Assert.Same(cancelled, ok.Value);
        Assert.Equal(4, lifecycle.LastOrderId);
        Assert.Same(request, lifecycle.LastCancelRequest);
        Assert.Equal(AuthenticatedUserId, lifecycle.LastUserId);
    }

    private static OrdersController CreateController(
        FakeOrderQueries? queries = null,
        FakeOrderPlacementService? placement = null,
        FakeOrderLifecycleService? lifecycle = null,
        int? userId = AuthenticatedUserId)
    {
        var claims = userId is int id
            ? new[] { new Claim(ClaimTypes.NameIdentifier, id.ToString()) }
            : Array.Empty<Claim>();

        return new OrdersController(
            queries ?? new FakeOrderQueries(),
            placement ?? new FakeOrderPlacementService(),
            lifecycle ?? new FakeOrderLifecycleService())
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(claims, "Test"))
                }
            }
        };
    }

    private static OrderResponse SampleOrder(int id) => new()
    {
        Id = id,
        ArtworkListingId = 9,
        ArtworkTitle = "Sunset",
        BuyerId = AuthenticatedUserId,
        BuyerDisplayName = "Buyer",
        SellerId = 20,
        SellerDisplayName = "Seller",
        Price = 80m,
        Status = OrderStatus.Pending
    };

    private sealed class FakeOrderQueries : IOrderQueries
    {
        public bool GetMyOrdersCalled { get; private set; }
        public bool GetByIdCalled { get; private set; }
        public int LastUserId { get; private set; }
        public int LastOrderId { get; private set; }
        public string? LastRole { get; private set; }
        public ServiceResult<List<OrderResponse>> MyOrdersResult { get; set; } =
            ServiceResult<List<OrderResponse>>.Success([]);
        public ServiceResult<OrderResponse> ByIdResult { get; set; } =
            ServiceResult<OrderResponse>.NotFound("Not found");

        public Task<ServiceResult<List<OrderResponse>>> GetMyOrdersAsync(int userId, string? role)
        {
            GetMyOrdersCalled = true;
            LastUserId = userId;
            LastRole = role;
            return Task.FromResult(MyOrdersResult);
        }

        public Task<ServiceResult<OrderResponse>> GetByIdAsync(int id, int userId)
        {
            GetByIdCalled = true;
            LastOrderId = id;
            LastUserId = userId;
            return Task.FromResult(ByIdResult);
        }
    }

    private sealed class FakeOrderPlacementService : IOrderPlacementService
    {
        public bool CreateCalled { get; private set; }
        public CreateOrderRequest? LastRequest { get; private set; }
        public int LastBuyerId { get; private set; }
        public ServiceResult<OrderResponse> CreateResult { get; set; } =
            ServiceResult<OrderResponse>.BadRequest("Invalid");

        public Task<ServiceResult<OrderResponse>> CreateOrderAsync(CreateOrderRequest request, int buyerId)
        {
            CreateCalled = true;
            LastRequest = request;
            LastBuyerId = buyerId;
            return Task.FromResult(CreateResult);
        }

        public Task<ServiceResult<OrderResponse>> CreateOrderFromOfferAsync(int listingId, int buyerId, decimal agreedPrice) =>
            Task.FromResult(CreateResult);
    }

    private sealed class FakeOrderLifecycleService : IOrderLifecycleService
    {
        public bool HandoverCalled { get; private set; }
        public bool ReceiptCalled { get; private set; }
        public bool CancelCalled { get; private set; }
        public int LastOrderId { get; private set; }
        public int LastUserId { get; private set; }
        public CancelOrderRequest? LastCancelRequest { get; private set; }
        public ServiceResult<OrderResponse> HandoverResult { get; set; } =
            ServiceResult<OrderResponse>.BadRequest("Invalid");
        public ServiceResult<OrderResponse> ReceiptResult { get; set; } =
            ServiceResult<OrderResponse>.BadRequest("Invalid");
        public ServiceResult<OrderResponse> CancelResult { get; set; } =
            ServiceResult<OrderResponse>.BadRequest("Invalid");

        public Task<ServiceResult<OrderResponse>> ConfirmHandoverAsync(int id, int sellerId)
        {
            HandoverCalled = true;
            LastOrderId = id;
            LastUserId = sellerId;
            return Task.FromResult(HandoverResult);
        }

        public Task<ServiceResult<OrderResponse>> ConfirmReceiptAsync(int id, int buyerId)
        {
            ReceiptCalled = true;
            LastOrderId = id;
            LastUserId = buyerId;
            return Task.FromResult(ReceiptResult);
        }

        public Task<ServiceResult<OrderResponse>> CancelOrderAsync(int id, CancelOrderRequest? request, int userId)
        {
            CancelCalled = true;
            LastOrderId = id;
            LastCancelRequest = request;
            LastUserId = userId;
            return Task.FromResult(CancelResult);
        }
    }
}
