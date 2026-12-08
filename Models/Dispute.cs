using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace ARTISTO.Models;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum DisputeStatus
{
    Open,
    Resolved
}

public class Dispute
{
    public int Id { get; set; }

    public int OrderId { get; set; }

    [JsonIgnore]
    public Order? Order { get; set; }

    public int ReporterId { get; set; }

    [JsonIgnore]
    public User? Reporter { get; set; }

    [Required]
    [MaxLength(1000)]
    public string Reason { get; set; } = string.Empty;

    [ConcurrencyCheck]
    public DisputeStatus Status { get; set; } = DisputeStatus.Open;

    [MaxLength(1000)]
    public string? Resolution { get; set; }

    public int? ResolvedByAdminId { get; set; }

    [JsonIgnore]
    public User? ResolvedByAdmin { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public DateTime? ResolvedAtUtc { get; set; }
}
