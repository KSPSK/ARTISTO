using ARTISTO.Data;
using ARTISTO.Models;

namespace ARTISTO.Services;

public sealed class ConversationQueries(IChatRepository chat) : IConversationQueries
{
    public async Task<ServiceResult<List<ConversationSummaryResponse>>> GetUserConversationsAsync(int userId)
    {
        var user = await chat.GetUserByIdAsync(userId);
        if (user is null)
        {
            return ServiceResult<List<ConversationSummaryResponse>>.Unauthorized("A valid user account is required to access conversations.");
        }

        var conversations = await chat.GetConversationsForUserAsync(userId);
        var summaries = conversations
            .Select(c => ChatResponseMapper.ToSummaryResponse(c, userId))
            .ToList();

        return ServiceResult<List<ConversationSummaryResponse>>.Success(summaries);
    }

    public async Task<ServiceResult<ConversationDetailsResponse>> GetConversationByIdAsync(int conversationId, int userId)
    {
        var user = await chat.GetUserByIdAsync(userId);
        if (user is null)
        {
            return ServiceResult<ConversationDetailsResponse>.Unauthorized("A valid user account is required to access conversations.");
        }

        var conversation = await chat.GetConversationByIdAsync(conversationId);
        if (conversation is null)
        {
            return ServiceResult<ConversationDetailsResponse>.NotFound($"Conversation {conversationId} was not found.");
        }

        if (!conversation.IsParticipant(userId))
        {
            return ServiceResult<ConversationDetailsResponse>.Forbidden("Only participants of this conversation can access it.");
        }

        return ServiceResult<ConversationDetailsResponse>.Success(ChatResponseMapper.ToDetailsResponse(conversation, userId));
    }

    public async Task<ServiceResult<IReadOnlyList<ChatMessageResponse>>> GetMessagesAsync(int conversationId, int userId)
    {
        var detailsResult = await GetConversationByIdAsync(conversationId, userId);
        if (!detailsResult.IsSuccess)
        {
            return new ServiceResult<IReadOnlyList<ChatMessageResponse>>(default, detailsResult.Status, detailsResult.ErrorMessage);
        }

        return ServiceResult<IReadOnlyList<ChatMessageResponse>>.Success(detailsResult.Value!.Messages);
    }
}
