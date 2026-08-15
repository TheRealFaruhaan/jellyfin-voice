using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Jellyfin.Server.MediaAcquisition.Models;

/// <summary>
/// Information about a missing TV episode.
/// </summary>
public class MissingEpisodeInfo
{
    /// <summary>
    /// Gets or sets the series ID.
    /// </summary>
    [JsonPropertyName("seriesId")]
    public Guid SeriesId { get; set; }

    /// <summary>
    /// Gets or sets the series name.
    /// </summary>
    [JsonPropertyName("seriesName")]
    public string SeriesName { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the season ID.
    /// </summary>
    [JsonPropertyName("seasonId")]
    public Guid? SeasonId { get; set; }

    /// <summary>
    /// Gets or sets the season number.
    /// </summary>
    [JsonPropertyName("seasonNumber")]
    public int SeasonNumber { get; set; }

    /// <summary>
    /// Gets or sets the episode ID (if virtual episode exists).
    /// </summary>
    [JsonPropertyName("episodeId")]
    public Guid? EpisodeId { get; set; }

    /// <summary>
    /// Gets or sets the episode number.
    /// </summary>
    [JsonPropertyName("episodeNumber")]
    public int EpisodeNumber { get; set; }

    /// <summary>
    /// Gets or sets the episode name.
    /// </summary>
    [JsonPropertyName("episodeName")]
    public string? EpisodeName { get; set; }

    /// <summary>
    /// Gets or sets the air date.
    /// </summary>
    [JsonPropertyName("airDate")]
    public DateTime? AirDate { get; set; }

    /// <summary>
    /// Gets or sets the overview.
    /// </summary>
    [JsonPropertyName("overview")]
    public string? Overview { get; set; }

    /// <summary>
    /// Gets or sets the provider IDs for the series.
    /// </summary>
    [JsonPropertyName("seriesProviderIds")]
    public Dictionary<string, string> SeriesProviderIds { get; set; } = new();

    /// <summary>
    /// Gets or sets a value indicating whether this episode has an active download.
    /// </summary>
    [JsonPropertyName("hasActiveDownload")]
    public bool HasActiveDownload { get; set; }

    /// <summary>
    /// Gets or sets the active download ID if any.
    /// </summary>
    [JsonPropertyName("activeDownloadId")]
    public Guid? ActiveDownloadId { get; set; }

    /// <summary>
    /// Gets the display string for the episode (e.g., "S01E05").
    /// </summary>
    public string EpisodeCode => $"S{SeasonNumber:D2}E{EpisodeNumber:D2}";
}
