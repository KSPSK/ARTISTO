using ARTISTO.Data;
using ARTISTO.Models;
using Microsoft.EntityFrameworkCore;

namespace ARTISTO.Services;

public sealed class NotificationInbox(ArtistoDbContext db) : INotificationInbox
{
    public async Task<ServiceResult<NotificationPageResponse>> GetPageAsync(int userId, int page, int pageSize, CancellationToken cancellationToken)
    {
        if (page < 1 || pageSize is < 1 or > 100)
        {
            return ServiceResult<NotificationPageResponse>.BadRequest(
                "Page must be at least 1 and page size must be between 1 and 100.");
        }

        var offset = (page - 1L) * pageSize;

        if (offset > int.MaxValue)
        {
            return ServiceResult<NotificationPageResponse>.BadRequest("The requested page is too large.");
        }

        var query = db.Notifications
            .AsNoTracking()
            .Where(notification => notification.UserId == userId);

        var totalCount = await query.CountAsync(cancellationToken);

        var notifications = await query
            .OrderByDescending(notification => notification.CreatedAtUtc)
            .ThenByDescending(notification => notification.Id)
            .Skip((int)offset)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var items = notifications
            .Select(notification => new NotificationResponse(
                notification.Id,
                notification.Type.ToString(),
                notification.Message,
                notification.Link,
                notification.CreatedAtUtc,
                notification.ReadAtUtc))
            .ToList();

        return ServiceResult<NotificationPageResponse>.Success(
            new NotificationPageResponse(items, page, pageSize, totalCount));
    }

    public Task<int> GetUnreadCountAsync(int userId, CancellationToken cancellationToken)
    {
        return db.Notifications.CountAsync(
            notification => notification.UserId == userId
                && notification.ReadAtUtc == null,
            cancellationToken);
    }

    public async Task<bool> MarkAsReadAsync(int userId, int id, CancellationToken cancellationToken)
    {
        var query = db.Notifications.Where(
            notification => notification.Id == id && notification.UserId == userId);

        var readAtUtc = DateTime.UtcNow;

        var updated = await query
            .Where(notification => notification.ReadAtUtc == null)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(
                    notification => notification.ReadAtUtc,
                    (DateTime?)readAtUtc),
                cancellationToken);

        return updated > 0 || await query.AnyAsync(cancellationToken);
    }

    public Task MarkAllAsReadAsync(int userId, CancellationToken cancellationToken)
    {
        var readAtUtc = DateTime.UtcNow;

        return db.Notifications
            .Where(notification => notification.UserId == userId
                && notification.ReadAtUtc == null)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(
                    notification => notification.ReadAtUtc,
                    (DateTime?)readAtUtc),
                cancellationToken);
    }
}
