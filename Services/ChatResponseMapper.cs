using ARTISTO.Models;

namespace ARTISTO.Services;

internal static class ChatResponseMapper
{
    public static ConversationSummaryResponse ToSummaryResponse(Conversation conversation, int viewerUserId)
    {
        var isUserOne = conversation.UserOneId == viewerUserId;
        var otherUserId = isUserOne ? conversation.UserTwoId : conversation.UserOneId;
        var otherUser = isUserOne ? conversation.UserTwo : conversation.UserOne;

        var lastMessage = conversation.Messages
            .OrderByDescending(m => m.SentAtUtc)
            .ThenByDescending(m => m.Id)
            .FirstOrDefault();

        return new ConversationSummaryResponse
        {
            Id = conversation.Id,
            OtherUserId = otherUserId,
            OtherUserDisplayName = otherUser?.DisplayName ?? string.Empty,
            ArtworkListingId = conversation.ArtworkListingId,
            ArtworkTitle = conversation.ArtworkListing?.Title,
            LastMessage = lastMessage is null ? null : ToMessageResponse(lastMessage),
            CreatedAtUtc = conversation.CreatedAtUtc,
            LastMessageAtUtc = conversation.LastMessageAtUtc
        };
    }

    public static ConversationDetailsResponse ToDetailsResponse(Conversation conversation, int viewerUserId)
    {
        var isUserOne = conversation.UserOneId == viewerUserId;
        var otherUserId = isUserOne ? conversation.UserTwoId : conversation.UserOneId;
        var otherUser = isUserOne ? conversation.UserTwo : conversation.UserOne;

        var orderedMessages = conversation.Messages
            .OrderBy(m => m.SentAtUtc)
            .ThenBy(m => m.Id)
            .Select(ToMessageResponse)
            .ToList();

        return new ConversationDetailsResponse
        {
            Id = conversation.Id,
            OtherUserId = otherUserId,
            OtherUserDisplayName = otherUser?.DisplayName ?? string.Empty,
            ArtworkListingId = conversation.ArtworkListingId,
            ArtworkTitle = conversation.ArtworkListing?.Title,
            CreatedAtUtc = conversation.CreatedAtUtc,
            LastMessageAtUtc = conversation.LastMessageAtUtc,
            Messages = orderedMessages
        };
    }

    public static ChatMessageResponse ToMessageResponse(ChatMessage message)
    {
        return new ChatMessageResponse
        {
            Id = message.Id,
            ConversationId = message.ConversationId,
            SenderId = message.SenderId,
            SenderDisplayName = message.Sender?.DisplayName ?? string.Empty,
            Content = message.Content,
            SentAtUtc = message.SentAtUtc
        };
    }
}
