using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json.Serialization;

namespace ARTISTO.Models;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ArtworkCategory
{
    Painting,
    Drawing,
    Photography,
    Sculpture,
    DigitalArt,
    Other
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ArtworkListingStatus
{
    Available,
    Reserved,
    Sold
}

public class ArtworkListing : IComparable<ArtworkListing>
{
    public int Id { get; set; }

    [Required]
    public string Title { get; set; } = string.Empty;

    [MaxLength(1000)]
    public string Description { get; set; } = string.Empty;

    [Range(0.01, 1000000)]
    public decimal Price { get; set; }

    [Required]
    public string CreatorName { get; set; } = string.Empty;

    public ArtworkCategory Category { get; set; }

    [ConcurrencyCheck]
    public ArtworkListingStatus Status { get; set; } = ArtworkListingStatus.Available;

    [JsonIgnore]
    public bool IsRemoved { get; set; }

    public bool LocalPickupAvailable { get; set; }

    public string? ImageUrl { get; set; }

    public int? UserId { get; set; }

    [JsonIgnore]
    public User? User { get; set; }

    [NotMapped]
    public bool IsAvailable => !IsRemoved && Status == ArtworkListingStatus.Available;

    [NotMapped]
    public bool HasImage => !string.IsNullOrWhiteSpace(ImageUrl);

    public int CompareTo(ArtworkListing? other)
    {
        if (other is null)
        {
            return 1;
        }

        return Price.CompareTo(other.Price);
    }
}
