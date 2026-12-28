using System.Text.Json.Serialization;

namespace Jellyfin.Plugin.Filmweb.Model;

/// <summary>
/// The Filmweb rating of one library episode, persisted in the on-disk cache. Value is null when Filmweb has no
/// matching episode or no rating for it.
/// </summary>
public sealed class EpisodeRating
{
    [JsonPropertyName("itemId")]
    public Guid ItemId { get; set; }

    [JsonPropertyName("fetchedUtc")]
    public DateTimeOffset FetchedUtc { get; set; }

    /// <summary>Gets or sets the Filmweb id of the series the lookup was made with (a corrected id invalidates the entry).</summary>
    [JsonPropertyName("filmwebSeriesId")]
    public string FilmwebSeriesId { get; set; } = string.Empty;

    [JsonPropertyName("filmwebEpisodeId")]
    public long? FilmwebEpisodeId { get; set; }

    [JsonPropertyName("value")]
    public double? Value { get; set; }

    [JsonPropertyName("votes")]
    public int? Votes { get; set; }

    [JsonPropertyName("url")]
    public string? Url { get; set; }

    /// <summary>Gets or sets a value indicating whether the lookup failed (network or Filmweb error) and should be retried soon.</summary>
    [JsonPropertyName("failed")]
    public bool Failed { get; set; }
}
