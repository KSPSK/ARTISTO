using ARTISTO.Models;

namespace ARTISTO.Services;

public interface INotificationInbox
{
    Task<ServiceResult<NotificationPageResponse>> GetPageAsync(int userId, int page, int pageSize, CancellationToken cancellationToken);
    Task<int> GetUnreadCountAsync(int userId, CancellationToken cancellationToken);
    Task<bool> MarkAsReadAsync(int userId, int id, CancellationToken cancellationToken);
    Task MarkAllAsReadAsync(int userId, CancellationToken cancellationToken);
}
