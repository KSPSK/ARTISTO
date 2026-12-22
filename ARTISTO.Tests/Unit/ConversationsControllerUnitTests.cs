using System.Security.Claims;
using ARTISTO.Controllers;
using ARTISTO.Models;
using ARTISTO.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Xunit;

namespace ARTISTO.Tests;

public class ConversationsControllerUnitTests
{
    private const int AuthenticatedUserId = 31;

    [Fact]
    public async Task GetConversations_WithoutUserClaim_ReturnsUnauthorizedWithoutCallingService()
    {
        var queries = new FakeConversationQueries();
        var controller = CreateController(queries: queries, userId: null);

        var response = await controller.GetConversations();

        Assert.IsType<UnauthorizedObjectResult>(response.Result);
        Assert.False(queries.GetUserConversationsCalled);
    }

    [Fact]
    public async Task GetConversations_WhenAuthenticated_ForwardsUserId()
    {
        var expected = new List<ConversationSummaryResponse> { new() { Id = 1, OtherUserId = 2 } };
        var queries = new FakeConversationQueries
        {
            UserConversationsResult = ServiceResult<List<ConversationSummaryResponse>>.Success(expected)
        };
        var controller = CreateController(queries: queries);

        var response = await controller.GetConversations();

        var ok = Assert.IsType<OkObjectResult>(response.Result);
        Assert.Same(expected, ok.Value);
        Assert.Equal(AuthenticatedUserId, queries.LastUserId);
    }

    [Fact]
    public async Task StartOrGetConversation_WithoutUserClaim_ReturnsUnauthorizedWithoutCallingService()
    {
        var starter = new FakeConversationStarter();
        var controller = CreateController(starter: starter, userId: null);

        var response = await controller.StartOrGetConversation(new StartConversationRequest { ParticipantId = 2 });

        Assert.IsType<UnauthorizedObjectResult>(response.Result);
        Assert.False(starter.StartCalled);
    }

    [Fact]
    public async Task StartOrGetConversation_WhenSuccessful_ReturnsCreatedAtGetById()
    {
        var conversation = new ConversationDetailsResponse { Id = 8, OtherUserId = 2 };
        var request = new StartConversationRequest { ParticipantId = 2, InitialMessage = "Hello" };
        var starter = new FakeConversationStarter
        {
            StartResult = ServiceResult<ConversationDetailsResponse>.Success(conversation)
        };
        var controller = CreateController(starter: starter);

        var response = await controller.StartOrGetConversation(request);

        var created = Assert.IsType<CreatedAtActionResult>(response.Result);
        Assert.Equal(nameof(ConversationsController.GetById), created.ActionName);
        Assert.Equal(8, created.RouteValues?["id"]);
        Assert.Same(conversation, created.Value);
        Assert.Same(request, starter.LastRequest);
        Assert.Equal(AuthenticatedUserId, starter.LastUserId);
    }

    [Fact]
    public async Task GetById_WithoutUserClaim_ReturnsUnauthorizedWithoutCallingService()
    {
        var queries = new FakeConversationQueries();
        var controller = CreateController(queries: queries, userId: null);

        var response = await controller.GetById(8);

        Assert.IsType<UnauthorizedObjectResult>(response.Result);
        Assert.False(queries.GetByIdCalled);
    }

    [Fact]
    public async Task GetById_WhenAuthenticated_ForwardsConversationAndUserId()
    {
        var expected = new ConversationDetailsResponse { Id = 8, OtherUserId = 2 };
        var queries = new FakeConversationQueries
        {
            ConversationByIdResult = ServiceResult<ConversationDetailsResponse>.Success(expected)
        };
        var controller = CreateController(queries: queries);

        var response = await controller.GetById(8);

        var ok = Assert.IsType<OkObjectResult>(response.Result);
        Assert.Same(expected, ok.Value);
        Assert.Equal(8, queries.LastConversationId);
        Assert.Equal(AuthenticatedUserId, queries.LastUserId);
    }

    [Fact]
    public async Task GetMessages_WithoutUserClaim_ReturnsUnauthorizedWithoutCallingService()
    {
        var queries = new FakeConversationQueries();
        var controller = CreateController(queries: queries, userId: null);

        var response = await controller.GetMessages(8);

        Assert.IsType<UnauthorizedObjectResult>(response.Result);
        Assert.False(queries.GetMessagesCalled);
    }

    [Fact]
    public async Task GetMessages_WhenAuthenticated_ForwardsConversationAndUserId()
    {
        IReadOnlyList<ChatMessageResponse> expected = [new() { Id = 1, ConversationId = 8, Content = "Hi" }];
        var queries = new FakeConversationQueries
        {
            MessagesResult = ServiceResult<IReadOnlyList<ChatMessageResponse>>.Success(expected)
        };
        var controller = CreateController(queries: queries);

        var response = await controller.GetMessages(8);

        var ok = Assert.IsType<OkObjectResult>(response.Result);
        Assert.Same(expected, ok.Value);
        Assert.Equal(8, queries.LastConversationId);
        Assert.Equal(AuthenticatedUserId, queries.LastUserId);
    }

    [Fact]
    public async Task SendMessage_WithoutUserClaim_ReturnsUnauthorizedWithoutCallingService()
    {
        var sender = new FakeMessageSender();
        var controller = CreateController(sender: sender, userId: null);

        var response = await controller.SendMessage(8, new SendMessageRequest { Content = "Hi" });

        Assert.IsType<UnauthorizedObjectResult>(response.Result);
        Assert.False(sender.SendCalled);
    }

    [Fact]
    public async Task SendMessage_WhenSuccessful_Returns201WithMessage()
    {
        var createdMessage = new ChatMessageResponse { Id = 4, ConversationId = 8, Content = "Hi" };
        var request = new SendMessageRequest { Content = "Hi" };
        var sender = new FakeMessageSender
        {
            SendResult = ServiceResult<ChatMessageResponse>.Success(createdMessage)
        };
        var controller = CreateController(sender: sender);

        var response = await controller.SendMessage(8, request);

        var created = Assert.IsType<ObjectResult>(response.Result);
        Assert.Equal(StatusCodes.Status201Created, created.StatusCode);
        Assert.Same(createdMessage, created.Value);
        Assert.Equal(8, sender.LastConversationId);
        Assert.Same(request, sender.LastRequest);
        Assert.Equal(AuthenticatedUserId, sender.LastSenderId);
    }

    [Fact]
    public async Task StartOrGetConversation_WhenServiceReturnsNotFound_Returns404WithoutCreatedAtAction()
    {
        var starter = new FakeConversationStarter
        {
            StartResult = ServiceResult<ConversationDetailsResponse>.NotFound("User 2 was not found.")
        };
        var controller = CreateController(starter: starter);

        var response = await controller.StartOrGetConversation(new StartConversationRequest { ParticipantId = 2 });

        var notFound = Assert.IsType<NotFoundObjectResult>(response.Result);
        var error = Assert.IsType<ApiErrorResponse>(notFound.Value);
        Assert.Equal("User 2 was not found.", error.Message);
    }

    [Fact]
    public async Task SendMessage_WhenServiceReturnsForbidden_Returns403WithApiError()
    {
        var sender = new FakeMessageSender
        {
            SendResult = ServiceResult<ChatMessageResponse>.Forbidden("Only participants can send messages.")
        };
        var controller = CreateController(sender: sender);

        var response = await controller.SendMessage(8, new SendMessageRequest { Content = "Hi" });

        var forbidden = Assert.IsType<ObjectResult>(response.Result);
        Assert.Equal(StatusCodes.Status403Forbidden, forbidden.StatusCode);
        var error = Assert.IsType<ApiErrorResponse>(forbidden.Value);
        Assert.Equal("Only participants can send messages.", error.Message);
    }

    private static ConversationsController CreateController(
        FakeConversationQueries? queries = null,
        FakeConversationStarter? starter = null,
        FakeMessageSender? sender = null,
        int? userId = AuthenticatedUserId)
    {
        var claims = userId is int id
            ? new[] { new Claim(ClaimTypes.NameIdentifier, id.ToString()) }
            : Array.Empty<Claim>();

        return new ConversationsController(
            queries ?? new FakeConversationQueries(),
            starter ?? new FakeConversationStarter(),
            sender ?? new FakeMessageSender())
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

    private sealed class FakeConversationQueries : IConversationQueries
    {
        public bool GetUserConversationsCalled { get; private set; }
        public bool GetByIdCalled { get; private set; }
        public bool GetMessagesCalled { get; private set; }
        public int LastUserId { get; private set; }
        public int LastConversationId { get; private set; }

        public ServiceResult<List<ConversationSummaryResponse>> UserConversationsResult { get; set; } =
            ServiceResult<List<ConversationSummaryResponse>>.Success([]);
        public ServiceResult<ConversationDetailsResponse> ConversationByIdResult { get; set; } =
            ServiceResult<ConversationDetailsResponse>.NotFound("Not found");
        public ServiceResult<IReadOnlyList<ChatMessageResponse>> MessagesResult { get; set; } =
            ServiceResult<IReadOnlyList<ChatMessageResponse>>.Success([]);

        public Task<ServiceResult<List<ConversationSummaryResponse>>> GetUserConversationsAsync(int userId)
        {
            GetUserConversationsCalled = true;
            LastUserId = userId;
            return Task.FromResult(UserConversationsResult);
        }

        public Task<ServiceResult<ConversationDetailsResponse>> GetConversationByIdAsync(int conversationId, int userId)
        {
            GetByIdCalled = true;
            LastConversationId = conversationId;
            LastUserId = userId;
            return Task.FromResult(ConversationByIdResult);
        }

        public Task<ServiceResult<IReadOnlyList<ChatMessageResponse>>> GetMessagesAsync(int conversationId, int userId)
        {
            GetMessagesCalled = true;
            LastConversationId = conversationId;
            LastUserId = userId;
            return Task.FromResult(MessagesResult);
        }
    }

    private sealed class FakeConversationStarter : IConversationStarter
    {
        public bool StartCalled { get; private set; }
        public StartConversationRequest? LastRequest { get; private set; }
        public int LastUserId { get; private set; }
        public ServiceResult<ConversationDetailsResponse> StartResult { get; set; } =
            ServiceResult<ConversationDetailsResponse>.BadRequest("Invalid");

        public Task<ServiceResult<ConversationDetailsResponse>> StartOrGetConversationAsync(StartConversationRequest request, int currentUserId)
        {
            StartCalled = true;
            LastRequest = request;
            LastUserId = currentUserId;
            return Task.FromResult(StartResult);
        }
    }

    private sealed class FakeMessageSender : IMessageSender
    {
        public bool SendCalled { get; private set; }
        public int LastConversationId { get; private set; }
        public SendMessageRequest? LastRequest { get; private set; }
        public int LastSenderId { get; private set; }
        public ServiceResult<ChatMessageResponse> SendResult { get; set; } =
            ServiceResult<ChatMessageResponse>.BadRequest("Invalid");

        public Task<ServiceResult<ChatMessageResponse>> SendMessageAsync(int conversationId, SendMessageRequest request, int senderId)
        {
            SendCalled = true;
            LastConversationId = conversationId;
            LastRequest = request;
            LastSenderId = senderId;
            return Task.FromResult(SendResult);
        }
    }
}
