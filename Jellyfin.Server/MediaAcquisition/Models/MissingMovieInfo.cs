using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Jellyfin.Server.MediaAcquisition.Models;

/// <summary>
/// Information about a missing movie (from watchlist or wanted list).
/// </summary>
public class MissingMovieInfo
{
    /// <summary>
    /// Gets or sets the movie ID (if virtual item exists).
    /// </summary>
    [JsonPropertyName("movieId")]
    public Guid? MovieId { get; set; }

    /// <summary>
    /// Gets or sets the movie name.
    /// </summary>
    [JsonPropertyName("movieName")]
    public string MovieName { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the release year.
    /// </summary>
    [JsonPropertyName("year")]
    public int? Year { get; set; }

    /// <summary>
    /// Gets or sets the overview.
    /// </summary>
    [JsonPropertyName("overview")]
    public string? Overview { get; set; }

    /// <summary>
    /// Gets or sets the provider IDs.
    /// </summary>
    [JsonPropertyName("providerIds")]
    public Dictionary<string, string> ProviderIds { get; set; } = new();

    /// <summary>
    /// Gets or sets a value indicating whether this movie has an active download.
    /// </summary>
    [JsonPropertyName("hasActiveDownload")]
    public bool HasActiveDownload { get; set; }

    /// <summary>
    /// Gets or sets the active download ID if any.
    /// </summary>
    [JsonPropertyName("activeDownloadId")]
    public Guid? ActiveDownloadId { get; set; }

    /// <summary>
    /// Gets or sets the poster image URL.
    /// </summary>
    [JsonPropertyName("posterUrl")]
    public string? PosterUrl { get; set; }

    /// <summary>
    /// Gets the display string for the movie.
    /// </summary>
    public string DisplayName => Year.HasValue ? $"{MovieName} ({Year})" : MovieName;
}
