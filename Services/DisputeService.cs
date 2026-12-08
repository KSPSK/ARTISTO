using ARTISTO.Data;
using ARTISTO.Models;
using Microsoft.EntityFrameworkCore;

namespace ARTISTO.Services;

public class DisputeService : IDisputeService
{
    private readonly IDisputeRepository _disputeRepository;

    public DisputeService(IDisputeRepository disputeRepository)
    {
        _disputeRepository = disputeRepository;
    }

    public async Task<ServiceResult<DisputeResponse>> CreateDisputeAsync(int orderId, CreateDisputeRequest request, int reporterId)
    {
        var reporter = await _disputeRepository.GetUserByIdAsync(reporterId);
        if (reporter is null)
        {
            return ServiceResult<DisputeResponse>.Unauthorized("A valid user account is required to report a problem.");
        }

        var reason = request.Reason?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(reason) || reason.Length > 1000)
        {
            return ServiceResult<DisputeResponse>.BadRequest("Reason is required and must be at most 1000 characters.");
        }

        var order = await _disputeRepository.GetOrderWithListingAsync(orderId);
        if (order is null)
        {
            return ServiceResult<DisputeResponse>.NotFound($"Order {orderId} was not found.");
        }

        if (order.BuyerId != reporterId && order.SellerId != reporterId)
        {
            return ServiceResult<DisputeResponse>.Forbidden();
        }

        if (order.Status == OrderStatus.Cancelled)
        {
            return ServiceResult<DisputeResponse>.BadRequest("Cannot open a dispute for a cancelled order.");
        }

        if (await _disputeRepository.ExistsForOrderAsync(order.Id))
        {
            return ServiceResult<DisputeResponse>.Conflict("A dispute has already been opened for this order.");
        }

        var dispute = new Dispute
        {
            OrderId = order.Id,
            Order = order,
            ReporterId = reporterId,
            Reporter = reporter,
            Reason = reason,
            Status = DisputeStatus.Open,
            CreatedAtUtc = DateTime.UtcNow
        };

        await _disputeRepository.AddAsync(dispute);

        try
        {
            await _disputeRepository.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            return ServiceResult<DisputeResponse>.Conflict("A dispute has already been opened for this order.");
        }

        return ServiceResult<DisputeResponse>.Success(ToResponse(dispute));
    }

    public async Task<ServiceResult<DisputeResponse>> GetByOrderIdAsync(int orderId, int userId)
    {
        var user = await _disputeRepository.GetUserByIdAsync(userId);
        if (user is null)
        {
            return ServiceResult<DisputeResponse>.Unauthorized("The authentication session is invalid.");
        }

        var order = await _disputeRepository.GetOrderWithListingAsync(orderId);
        if (order is null)
        {
            return ServiceResult<DisputeResponse>.NotFound($"Order {orderId} was not found.");
        }

        if (order.BuyerId != userId && order.SellerId != userId && !user.IsAdmin)
        {
            return ServiceResult<DisputeResponse>.Forbidden();
        }

        var dispute = await _disputeRepository.GetByOrderIdAsync(orderId);
        if (dispute is null)
        {
            return ServiceResult<DisputeResponse>.NotFound($"No dispute was found for order {orderId}.");
        }

        return ServiceResult<DisputeResponse>.Success(ToResponse(dispute));
    }

    public async Task<ServiceResult<List<DisputeResponse>>> GetAllAsync(string? status, int userId)
    {
        var user = await _disputeRepository.GetUserByIdAsync(userId);
        if (user is null)
        {
            return ServiceResult<List<DisputeResponse>>.Unauthorized("The authentication session is invalid.");
        }

        if (!user.IsAdmin)
        {
            return ServiceResult<List<DisputeResponse>>.Forbidden();
        }

        DisputeStatus? parsedStatus = null;
        if (!string.IsNullOrWhiteSpace(status))
        {
            var trimmed = status.Trim();
            if (int.TryParse(trimmed, out _) ||
                !Enum.TryParse<DisputeStatus>(trimmed, ignoreCase: true, out var statusValue) ||
                !Enum.IsDefined(typeof(DisputeStatus), statusValue))
            {
                return ServiceResult<List<DisputeResponse>>.BadRequest("Status must be either 'Open' or 'Resolved'.");
            }

            parsedStatus = statusValue;
        }

        var disputes = await _disputeRepository.GetAllAsync(parsedStatus);
        return ServiceResult<List<DisputeResponse>>.Success(disputes.Select(ToResponse).ToList());
    }

    public async Task<ServiceResult<DisputeResponse>> ResolveDisputeAsync(int id, ResolveDisputeRequest request, int adminUserId)
    {
        var admin = await _disputeRepository.GetUserByIdAsync(adminUserId);
        if (admin is null)
        {
            return ServiceResult<DisputeResponse>.Unauthorized("The authentication session is invalid.");
        }

        if (!admin.IsAdmin)
        {
            return ServiceResult<DisputeResponse>.Forbidden();
        }

        var resolution = request.Resolution?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(resolution) || resolution.Length > 1000)
        {
            return ServiceResult<DisputeResponse>.BadRequest("Resolution is required and must be at most 1000 characters.");
        }

        var dispute = await _disputeRepository.GetByIdAsync(id, track: true);
        if (dispute is null)
        {
            return ServiceResult<DisputeResponse>.NotFound($"Dispute {id} was not found.");
        }

        if (dispute.Order is not null &&
            (dispute.Order.BuyerId == adminUserId || dispute.Order.SellerId == adminUserId))
        {
            return ServiceResult<DisputeResponse>.Forbidden();
        }

        if (dispute.Status != DisputeStatus.Open)
        {
            return ServiceResult<DisputeResponse>.Conflict("This dispute has already been resolved.");
        }

        dispute.Status = DisputeStatus.Resolved;
        dispute.Resolution = resolution;
        dispute.ResolvedByAdminId = adminUserId;
        dispute.ResolvedByAdmin = admin;
        dispute.ResolvedAtUtc = DateTime.UtcNow;

        try
        {
            await _disputeRepository.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            return ServiceResult<DisputeResponse>.Conflict("This dispute has already been resolved.");
        }

        return ServiceResult<DisputeResponse>.Success(ToResponse(dispute));
    }

    private static DisputeResponse ToResponse(Dispute dispute)
    {
        return new DisputeResponse
        {
            Id = dispute.Id,
            OrderId = dispute.OrderId,
            ArtworkTitle = dispute.Order?.ArtworkListing?.Title ?? string.Empty,
            BuyerId = dispute.Order?.BuyerId ?? 0,
            SellerId = dispute.Order?.SellerId ?? 0,
            ReporterId = dispute.ReporterId,
            ReporterDisplayName = dispute.Reporter?.DisplayName ?? string.Empty,
            Reason = dispute.Reason,
            Status = dispute.Status,
            Resolution = dispute.Resolution,
            ResolvedByAdminId = dispute.ResolvedByAdminId,
            ResolvedByAdminDisplayName = dispute.ResolvedByAdmin?.DisplayName,
            CreatedAtUtc = dispute.CreatedAtUtc,
            ResolvedAtUtc = dispute.ResolvedAtUtc
        };
    }
}
