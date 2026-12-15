using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace ARTISTO.Models;

public class User
{
    public int Id { get; set; }

    [Required]
    [MaxLength(50)]
    public string Username { get; set; } = string.Empty;

    [Required]
    public string Password { get; set; } = string.Empty;

    [Required]
    [MaxLength(100)]
    public string DisplayName { get; set; } = string.Empty;

    [MaxLength(1000)]
    public string Description { get; set; } = string.Empty;

    [Required]
    [MaxLength(100)]
    public string City { get; set; } = string.Empty;

    public bool IsAdmin { get; set; }

    [JsonIgnore]
    public bool IsBlocked { get; set; }

    [JsonIgnore]
    public int SessionVersion { get; set; }

    [JsonIgnore]
    public ICollection<ArtworkListing> ArtworkListings { get; set; } = new List<ArtworkListing>();

    [JsonIgnore]
    public ICollection<Order> Purchases { get; set; } = new List<Order>();

    [JsonIgnore]
    public ICollection<Order> Sales { get; set; } = new List<Order>();
}
