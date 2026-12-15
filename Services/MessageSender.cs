using ARTISTO.Data;
using ARTISTO.Models;

namespace ARTISTO.Services;

public sealed class MessageSender(IChatRepository chat) : IMessageSender
{
    public async Task<ServiceResult<ChatMessageResponse>> SendMessageAsync(int conversationId, SendMessageRequest request, int senderId)
    {
        var sender = await chat.GetUserByIdAsync(senderId);
        if (sender is null)
        {
            return ServiceResult<ChatMessageResponse>.Unauthorized("A valid user account is required to send a message.");
        }

        var conversation = await chat.GetConversationByIdAsync(conversationId);
        if (conversation is null)
        {
            return ServiceResult<ChatMessageResponse>.NotFound($"Conversation {conversationId} was not found.");
        }

        if (!conversation.IsParticipant(senderId))
        {
            return ServiceResult<ChatMessageResponse>.Forbidden("Only participants of this conversation can send messages.");
        }

        var trimmedContent = request.Content?.Trim() ?? string.Empty;
        if (trimmedContent.Length == 0)
        {
            return ServiceResult<ChatMessageResponse>.BadRequest("Message content cannot be blank.");
        }

        if (trimmedContent.Length > 2000)
        {
            return ServiceResult<ChatMessageResponse>.BadRequest("Message content cannot exceed 2000 characters.");
        }

        var now = DateTime.UtcNow;
        var message = new ChatMessage
        {
            ConversationId = conversation.Id,
            Conversation = conversation,
            SenderId = senderId,
            Sender = sender,
            Content = trimmedContent,
            SentAtUtc = now
        };

        conversation.LastMessageAtUtc = now;
        await chat.AddMessageAsync(message);
        await chat.SaveChangesAsync();

        return ServiceResult<ChatMessageResponse>.Success(ChatResponseMapper.ToMessageResponse(message));
    }
}
