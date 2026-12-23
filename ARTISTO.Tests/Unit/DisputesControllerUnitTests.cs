using System.Security.Claims;
using ARTISTO.Controllers;
using ARTISTO.Models;
using ARTISTO.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Xunit;

namespace ARTISTO.Tests;

public class DisputesControllerUnitTests
{
    private const int AuthenticatedUserId = 21;

    [Fact]
    public async Task CreateForOrder_WithoutUserClaim_ReturnsUnauthorizedWithoutCallingService()
    {
        var service = new FakeDisputeService();
        var controller = CreateController(service, userId: null);

        var response = await controller.CreateForOrder(5, new CreateDisputeRequest { Reason = "Damaged" });

        Assert.IsType<UnauthorizedObjectResult>(response.Result);
        Assert.False(service.CreateCalled);
    }

    [Fact]
    public async Task CreateForOrder_WhenSuccessful_ReturnsCreatedAtGetByOrderId()
    {
        var createdDispute = SampleDispute(id: 3, orderId: 5);
        var request = new CreateDisputeRequest { Reason = "Damaged" };
        var service = new FakeDisputeService
        {
            CreateResult = ServiceResult<DisputeResponse>.Success(createdDispute)
        };
        var controller = CreateController(service);

        var response = await controller.CreateForOrder(5, request);

        var created = Assert.IsType<CreatedAtActionResult>(response.Result);
        Assert.Equal(nameof(DisputesController.GetByOrderId), created.ActionName);
        Assert.Equal(5, created.RouteValues?["orderId"]);
        Assert.Same(createdDispute, created.Value);
        Assert.Equal(5, service.LastOrderId);
        Assert.Same(request, service.LastCreateRequest);
        Assert.Equal(AuthenticatedUserId, service.LastUserId);
    }

    [Fact]
    public async Task CreateForOrder_WhenServiceReturnsConflict_Returns409WithoutCreatedAtAction()
    {
        var service = new FakeDisputeService
        {
            CreateResult = ServiceResult<DisputeResponse>.Conflict("A dispute has already been opened.")
        };
        var controller = CreateController(service);

        var response = await controller.CreateForOrder(5, new CreateDisputeRequest { Reason = "Damaged" });

        var conflict = Assert.IsType<ConflictObjectResult>(response.Result);
        var error = Assert.IsType<ApiErrorResponse>(conflict.Value);
        Assert.Equal("A dispute has already been opened.", error.Message);
    }

    [Fact]
    public async Task GetByOrderId_WithoutUserClaim_ReturnsUnauthorizedWithoutCallingService()
    {
        var service = new FakeDisputeService();
        var controller = CreateController(service, userId: null);

        var response = await controller.GetByOrderId(5);

        Assert.IsType<UnauthorizedObjectResult>(response.Result);
        Assert.False(service.GetByOrderCalled);
    }

    [Fact]
    public async Task GetByOrderId_WhenAuthenticated_ForwardsOrderAndUserId()
    {
        var expected = SampleDispute(id: 3, orderId: 5);
        var service = new FakeDisputeService
        {
            GetByOrderResult = ServiceResult<DisputeResponse>.Success(expected)
        };
        var controller = CreateController(service);

        var response = await controller.GetByOrderId(5);

        var ok = Assert.IsType<OkObjectResult>(response.Result);
        Assert.Same(expected, ok.Value);
        Assert.Equal(5, service.LastOrderId);
        Assert.Equal(AuthenticatedUserId, service.LastUserId);
    }

    [Fact]
    public async Task GetAll_WithoutUserClaim_ReturnsUnauthorizedWithoutCallingService()
    {
        var service = new FakeDisputeService();
        var controller = CreateController(service, userId: null);

        var response = await controller.GetAll("Open");

        Assert.IsType<UnauthorizedObjectResult>(response.Result);
        Assert.False(service.GetAllCalled);
    }

    [Fact]
    public async Task GetAll_WhenAuthenticated_ForwardsStatusAndUserId()
    {
        var expected = new List<DisputeResponse> { SampleDispute(id: 3, orderId: 5) };
        var service = new FakeDisputeService
        {
            GetAllResult = ServiceResult<List<DisputeResponse>>.Success(expected)
        };
        var controller = CreateController(service);

        var response = await controller.GetAll("Open");

        var ok = Assert.IsType<OkObjectResult>(response.Result);
        Assert.Same(expected, ok.Value);
        Assert.Equal("Open", service.LastStatus);
        Assert.Equal(AuthenticatedUserId, service.LastUserId);
    }

    [Fact]
    public async Task Resolve_WithoutUserClaim_ReturnsUnauthorizedWithoutCallingService()
    {
        var service = new FakeDisputeService();
        var controller = CreateController(service, userId: null);

        var response = await controller.Resolve(3, new ResolveDisputeRequest { Resolution = "Refunded" });

        Assert.IsType<UnauthorizedObjectResult>(response.Result);
        Assert.False(service.ResolveCalled);
    }

    [Fact]
    public async Task Resolve_WhenAuthenticated_ForwardsDisputeRequestAndAdminId()
    {
        var resolved = SampleDispute(id: 3, orderId: 5);
        var request = new ResolveDisputeRequest { Resolution = "Refunded" };
        var service = new FakeDisputeService
        {
            ResolveResult = ServiceResult<DisputeResponse>.Success(resolved)
        };
        var controller = CreateController(service);

        var response = await controller.Resolve(3, request);

        var ok = Assert.IsType<OkObjectResult>(response.Result);
        Assert.Same(resolved, ok.Value);
        Assert.Equal(3, service.LastDisputeId);
        Assert.Same(request, service.LastResolveRequest);
        Assert.Equal(AuthenticatedUserId, service.LastUserId);
    }

    private static DisputesController CreateController(
        FakeDisputeService service,
        int? userId = AuthenticatedUserId)
    {
        var claims = userId is int id
            ? new[] { new Claim(ClaimTypes.NameIdentifier, id.ToString()) }
            : Array.Empty<Claim>();

        return new DisputesController(service)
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

    private static DisputeResponse SampleDispute(int id, int orderId) => new()
    {
        Id = id,
        OrderId = orderId,
        ArtworkTitle = "Sunset",
        BuyerId = 10,
        SellerId = 20,
        ReporterId = AuthenticatedUserId,
        ReporterDisplayName = "Buyer",
        Reason = "Damaged",
        Status = DisputeStatus.Open
    };

    private sealed class FakeDisputeService : IDisputeService
    {
        public bool CreateCalled { get; private set; }
        public bool GetByOrderCalled { get; private set; }
        public bool GetAllCalled { get; private set; }
        public bool ResolveCalled { get; private set; }
        public int LastOrderId { get; private set; }
        public int LastDisputeId { get; private set; }
        public int LastUserId { get; private set; }
        public string? LastStatus { get; private set; }
        public CreateDisputeRequest? LastCreateRequest { get; private set; }
        public ResolveDisputeRequest? LastResolveRequest { get; private set; }

        public ServiceResult<DisputeResponse> CreateResult { get; set; } =
            ServiceResult<DisputeResponse>.BadRequest("Invalid");
        public ServiceResult<DisputeResponse> GetByOrderResult { get; set; } =
            ServiceResult<DisputeResponse>.NotFound("Not found");
        public ServiceResult<List<DisputeResponse>> GetAllResult { get; set; } =
            ServiceResult<List<DisputeResponse>>.Success([]);
        public ServiceResult<DisputeResponse> ResolveResult { get; set; } =
            ServiceResult<DisputeResponse>.BadRequest("Invalid");

        public Task<ServiceResult<DisputeResponse>> CreateDisputeAsync(int orderId, CreateDisputeRequest request, int reporterId)
        {
            CreateCalled = true;
            LastOrderId = orderId;
            LastCreateRequest = request;
            LastUserId = reporterId;
            return Task.FromResult(CreateResult);
        }

        public Task<ServiceResult<DisputeResponse>> GetByOrderIdAsync(int orderId, int userId)
        {
            GetByOrderCalled = true;
            LastOrderId = orderId;
            LastUserId = userId;
            return Task.FromResult(GetByOrderResult);
        }

        public Task<ServiceResult<List<DisputeResponse>>> GetAllAsync(string? status, int userId)
        {
            GetAllCalled = true;
            LastStatus = status;
            LastUserId = userId;
            return Task.FromResult(GetAllResult);
        }

        public Task<ServiceResult<DisputeResponse>> ResolveDisputeAsync(int id, ResolveDisputeRequest request, int adminUserId)
        {
            ResolveCalled = true;
            LastDisputeId = id;
            LastResolveRequest = request;
            LastUserId = adminUserId;
            return Task.FromResult(ResolveResult);
        }
    }
}
