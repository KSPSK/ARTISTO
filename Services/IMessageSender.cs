using ARTISTO.Models;

namespace ARTISTO.Services;

public interface IMessageSender
{
    Task<ServiceResult<ChatMessageResponse>> SendMessageAsync(int conversationId, SendMessageRequest request, int senderId);
}
