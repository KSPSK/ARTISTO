using System.ComponentModel.DataAnnotations;

namespace ARTISTO.Models;

public sealed record CreateDisputeRequest
{
    [Required]
    [MaxLength(1000)]
    public string Reason { get; init; } = string.Empty;
}

public sealed record ResolveDisputeRequest
{
    [Required]
    [MaxLength(1000)]
    public string Resolution { get; init; } = string.Empty;
}

public sealed record DisputeResponse
{
    public int Id { get; init; }
    public int OrderId { get; init; }
    public string ArtworkTitle { get; init; } = string.Empty;
    public int BuyerId { get; init; }
    public int SellerId { get; init; }
    public int ReporterId { get; init; }
    public string ReporterDisplayName { get; init; } = string.Empty;
    public string Reason { get; init; } = string.Empty;
    public DisputeStatus Status { get; init; }
    public string? Resolution { get; init; }
    public int? ResolvedByAdminId { get; init; }
    public string? ResolvedByAdminDisplayName { get; init; }
    public DateTime CreatedAtUtc { get; init; }
    public DateTime? ResolvedAtUtc { get; init; }
}
