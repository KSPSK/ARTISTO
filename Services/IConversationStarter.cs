using ARTISTO.Models;

namespace ARTISTO.Services;

public interface IConversationStarter
{
    Task<ServiceResult<ConversationDetailsResponse>> StartOrGetConversationAsync(StartConversationRequest request, int currentUserId);
}
