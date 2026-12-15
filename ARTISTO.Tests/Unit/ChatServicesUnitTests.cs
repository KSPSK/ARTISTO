using ARTISTO.Data;
using ARTISTO.Models;
using ARTISTO.Services;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace ARTISTO.Tests;

public class ChatServicesUnitTests
{
    private const int OnaId = 1;
    private const int GeronimoId = 2;
    private const int RasaId = 3;

    [Fact]
    public async Task StartConversation_WithYourself_ReturnsBadRequest()
    {
        var repository = new FakeChatRepository();
        var service = new ConversationStarter(repository);

        var result = await service.StartOrGetConversationAsync(Start(OnaId), OnaId);

        Assert.Equal(ServiceStatus.BadRequest, result.Status);
        Assert.Null(repository.AddedConversation);
    }

    [Fact]
    public async Task StartConversation_WithBlankFirstMessage_ReturnsBadRequest()
    {
        var repository = new FakeChatRepository();
        var service = new ConversationStarter(repository);

        var result = await service.StartOrGetConversationAsync(Start(GeronimoId, message: "   "), OnaId);

        Assert.Equal(ServiceStatus.BadRequest, result.Status);
    }

    [Fact]
    public async Task StartConversation_WithUnknownParticipant_ReturnsNotFound()
    {
        var repository = new FakeChatRepository();
        var service = new ConversationStarter(repository);

        var result = await service.StartOrGetConversationAsync(Start(404), OnaId);

        Assert.Equal(ServiceStatus.NotFound, result.Status);
    }

    [Fact]
    public async Task StartConversation_AboutListingNeitherUserOwns_ReturnsBadRequest()
    {
        var repository = new FakeChatRepository
        {
            Listing = new ArtworkListing { Id = 5, Title = "Morning fog", UserId = RasaId }
        };
        var service = new ConversationStarter(repository);

        var result = await service.StartOrGetConversationAsync(Start(GeronimoId, listingId: 5), OnaId);

        Assert.Equal(ServiceStatus.BadRequest, result.Status);
        Assert.Null(repository.AddedConversation);
    }

    [Fact]
    public async Task StartConversation_New_SavesConversationWithTrimmedFirstMessage()
    {
        var repository = new FakeChatRepository
        {
            Listing = new ArtworkListing { Id = 5, Title = "Morning fog", UserId = GeronimoId }
        };
        var service = new ConversationStarter(repository);

        var result = await service.StartOrGetConversationAsync(
            Start(GeronimoId, listingId: 5, message: "  Is it framed?  "), OnaId);

        Assert.Equal(ServiceStatus.Success, result.Status);
        Assert.NotNull(repository.AddedConversation);
        Assert.Equal(1, repository.SaveCount);
        var conversation = result.Value!;
        Assert.Equal(GeronimoId, conversation.OtherUserId);
        Assert.Equal("Geronimo", conversation.OtherUserDisplayName);
        Assert.Equal("Morning fog", conversation.ArtworkTitle);
        var message = Assert.Single(conversation.Messages);
        Assert.Equal("Is it framed?", message.Content);
        Assert.Equal(OnaId, message.SenderId);
    }

    [Fact]
    public async Task StartConversation_WhenItAlreadyExists_AddsMessageToIt()
    {
        var existing = NewConversation();
        var repository = new FakeChatRepository { Conversation = existing };
        var service = new ConversationStarter(repository);

        var result = await service.StartOrGetConversationAsync(Start(GeronimoId, message: "Hello again"), OnaId);

        Assert.Equal(ServiceStatus.Success, result.Status);
        Assert.Null(repository.AddedConversation);
        Assert.Equal(existing.Id, result.Value!.Id);
        Assert.Equal("Hello again", Assert.Single(repository.AddedMessages).Content);
    }

    [Fact]
    public async Task StartConversation_WhenParallelRequestCreatesItFirst_ReusesThatConversation()
    {
        var createdByOtherRequest = NewConversation();
        var repository = new FakeChatRepository
        {
            FailFirstSave = true,
            ConversationAfterReset = createdByOtherRequest
        };
        var service = new ConversationStarter(repository);

        var result = await service.StartOrGetConversationAsync(Start(GeronimoId, message: "Hi"), OnaId);

        Assert.Equal(ServiceStatus.Success, result.Status);
        Assert.True(repository.ChangeTrackerReset);
        Assert.Equal(createdByOtherRequest.Id, result.Value!.Id);
        Assert.Equal("Hi", Assert.Single(repository.AddedMessages).Content);
    }

        [Fact]
    public async Task SendMessage_ByUserOutsideTheConversation_ReturnsForbidden()
    {
        var repository = new FakeChatRepository { Conversation = NewConversation() };
        var service = new MessageSender(repository);

        var result = await service.SendMessageAsync(10, new SendMessageRequest { Content = "Hi" }, RasaId);

        Assert.Equal(ServiceStatus.Forbidden, result.Status);
        Assert.Empty(repository.AddedMessages);
    }

    [Fact]
    public async Task SendMessage_WithBlankContent_ReturnsBadRequest()
    {
        var repository = new FakeChatRepository { Conversation = NewConversation() };
        var service = new MessageSender(repository);

        var result = await service.SendMessageAsync(10, new SendMessageRequest { Content = "   " }, OnaId);

        Assert.Equal(ServiceStatus.BadRequest, result.Status);
        Assert.Empty(repository.AddedMessages);
    }

    [Fact]
    public async Task SendMessage_ByParticipant_SavesTrimmedMessage()
    {
        var conversation = NewConversation();
        var repository = new FakeChatRepository { Conversation = conversation };
        var service = new MessageSender(repository);

        var result = await service.SendMessageAsync(10, new SendMessageRequest { Content = "  See you at 5.  " }, GeronimoId);

        Assert.Equal(ServiceStatus.Success, result.Status);
        Assert.Equal("See you at 5.", result.Value!.Content);
        Assert.Equal("Geronimo", result.Value.SenderDisplayName);
        Assert.Equal(1, repository.SaveCount);
        Assert.True(conversation.LastMessageAtUtc > DateTime.UtcNow.AddMinutes(-1));
    }

    [Fact]
    public async Task GetMessages_ForUserOutsideTheConversation_ReturnsForbidden()
    {
        var service = new ConversationQueries(new FakeChatRepository { Conversation = NewConversation() });

        var result = await service.GetMessagesAsync(10, RasaId);

        Assert.Equal(ServiceStatus.Forbidden, result.Status);
    }

    [Fact]
    public async Task GetUserConversations_ShowsOtherUserAndLatestMessage()
    {
        var conversation = NewConversation();
        conversation.Messages.Add(new ChatMessage { Id = 1, SenderId = OnaId, Content = "Hi", SentAtUtc = DateTime.UtcNow.AddMinutes(-5) });
        conversation.Messages.Add(new ChatMessage { Id = 2, SenderId = GeronimoId, Content = "Hello!", SentAtUtc = DateTime.UtcNow });
        var service = new ConversationQueries(new FakeChatRepository { Conversation = conversation });

        var result = await service.GetUserConversationsAsync(GeronimoId);

        Assert.Equal(ServiceStatus.Success, result.Status);
        var summary = Assert.Single(result.Value!);
        Assert.Equal(OnaId, summary.OtherUserId);
        Assert.Equal("Ona", summary.OtherUserDisplayName);
        Assert.Equal("Hello!", summary.LastMessage!.Content);
    }

    private static StartConversationRequest Start(int participantId, int? listingId = null, string? message = null) =>
        new() { ParticipantId = participantId, ArtworkListingId = listingId, InitialMessage = message };

    private static Conversation NewConversation() => new()
    {
        Id = 10,
        UserOneId = OnaId,
        UserOne = new User { Id = OnaId, DisplayName = "Ona" },
        UserTwoId = GeronimoId,
        UserTwo = new User { Id = GeronimoId, DisplayName = "Geronimo" },
        CreatedAtUtc = DateTime.UtcNow.AddDays(-1),
        LastMessageAtUtc = DateTime.UtcNow.AddDays(-1)
    };

    private sealed class FakeChatRepository : IChatRepository
    {
        private readonly Dictionary<int, User> _users = new()
        {
            [OnaId] = new User { Id = OnaId, Username = "ona", DisplayName = "Ona", City = "Vilnius" },
            [GeronimoId] = new User { Id = GeronimoId, Username = "geronimo", DisplayName = "Geronimo", City = "Kaunas" },
            [RasaId] = new User { Id = RasaId, Username = "rasa", DisplayName = "Rasa", City = "Klaipeda" }
        };

        public ArtworkListing? Listing { get; init; }
        public Conversation? Conversation { get; init; }
        public Conversation? ConversationAfterReset { get; init; }
        public bool FailFirstSave { get; init; }
        public Conversation? AddedConversation { get; private set; }
        public List<ChatMessage> AddedMessages { get; } = new();
        public bool ChangeTrackerReset { get; private set; }
        public int SaveCount { get; private set; }

        public Task<User?> GetUserByIdAsync(int userId) =>
            Task.FromResult(_users.GetValueOrDefault(userId));

        public Task<ArtworkListing?> GetArtworkListingByIdAsync(int listingId) =>
            Task.FromResult(Listing?.Id == listingId ? Listing : null);

        public Task<List<Conversation>> GetConversationsForUserAsync(int userId) =>
            Task.FromResult(Conversation is not null && Conversation.IsParticipant(userId)
                ? new List<Conversation> { Conversation }
                : new List<Conversation>());

        public Task<Conversation?> GetConversationByIdAsync(int id) =>
            Task.FromResult(Conversation?.Id == id ? Conversation : null);

        public Task<Conversation?> GetConversationByParticipantsAsync(int userOneId, int userTwoId, int? artworkListingId) =>
            Task.FromResult(ChangeTrackerReset ? ConversationAfterReset : Conversation);

        public Task AddConversationAsync(Conversation conversation)
        {
            AddedConversation = conversation;
            return Task.CompletedTask;
        }

        public Task AddMessageAsync(ChatMessage message)
        {
            AddedMessages.Add(message);
            return Task.CompletedTask;
        }

        public void ResetChangeTracker() => ChangeTrackerReset = true;

        public Task SaveChangesAsync()
        {
            if (FailFirstSave && !ChangeTrackerReset)
            {
                throw new DbUpdateException("Conversation already exists.");
            }

            SaveCount++;
            return Task.CompletedTask;
        }
    }
}
