using ARTISTO.Models;

namespace ARTISTO.Services;

public interface IConversationQueries
{
    Task<ServiceResult<List<ConversationSummaryResponse>>> GetUserConversationsAsync(int userId);
    Task<ServiceResult<ConversationDetailsResponse>> GetConversationByIdAsync(int conversationId, int userId);
    Task<ServiceResult<IReadOnlyList<ChatMessageResponse>>> GetMessagesAsync(int conversationId, int userId);
}
