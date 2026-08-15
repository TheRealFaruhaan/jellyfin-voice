using System;
using Jellyfin.Server.MediaAcquisition.Data.Entities;
using System.Text.Json.Serialization;

namespace Jellyfin.Server.MediaAcquisition.Models;

/// <summary>
/// Data transfer object for torrent downloads.
/// </summary>
public class DownloadDto
{
    /// <summary>
    /// Gets or sets the download ID.
    /// </summary>
    [JsonPropertyName("id")]
    public Guid Id { get; set; }

    /// <summary>
    /// Gets or sets the torrent hash.
    /// </summary>
    [JsonPropertyName("torrentHash")]
    public string TorrentHash { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the name.
    /// </summary>
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the media type.
    /// </summary>
    [JsonPropertyName("mediaType")]
    public string MediaType { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the series ID.
    /// </summary>
    [JsonPropertyName("seriesId")]
    public Guid? SeriesId { get; set; }

    /// <summary>
    /// Gets or sets the series name.
    /// </summary>
    [JsonPropertyName("seriesName")]
    public string? SeriesName { get; set; }

    /// <summary>
    /// Gets or sets the season number.
    /// </summary>
    [JsonPropertyName("seasonNumber")]
    public int? SeasonNumber { get; set; }

    /// <summary>
    /// Gets or sets the episode number.
    /// </summary>
    [JsonPropertyName("episodeNumber")]
    public int? EpisodeNumber { get; set; }

    /// <summary>
    /// Gets or sets the movie ID.
    /// </summary>
    [JsonPropertyName("movieId")]
    public Guid? MovieId { get; set; }

    /// <summary>
    /// Gets or sets the movie name.
    /// </summary>
    [JsonPropertyName("movieName")]
    public string? MovieName { get; set; }

    /// <summary>
    /// Gets or sets the state.
    /// </summary>
    [JsonPropertyName("state")]
    public string State { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the progress (0-100).
    /// </summary>
    [JsonPropertyName("progress")]
    public double Progress { get; set; }

    /// <summary>
    /// Gets or sets the total size in bytes.
    /// </summary>
    [JsonPropertyName("totalSize")]
    public long TotalSize { get; set; }

    /// <summary>
    /// Gets or sets the downloaded size in bytes.
    /// </summary>
    [JsonPropertyName("downloadedSize")]
    public long DownloadedSize { get; set; }

    /// <summary>
    /// Gets or sets the download speed in bytes/second.
    /// </summary>
    [JsonPropertyName("downloadSpeed")]
    public long DownloadSpeed { get; set; }

    /// <summary>
    /// Gets or sets the upload speed in bytes/second.
    /// </summary>
    [JsonPropertyName("uploadSpeed")]
    public long UploadSpeed { get; set; }

    /// <summary>
    /// Gets or sets the number of seeders.
    /// </summary>
    [JsonPropertyName("seeders")]
    public int Seeders { get; set; }

    /// <summary>
    /// Gets or sets the number of leechers.
    /// </summary>
    [JsonPropertyName("leechers")]
    public int Leechers { get; set; }

    /// <summary>
    /// Gets or sets the ETA in seconds.
    /// </summary>
    [JsonPropertyName("eta")]
    public long? Eta { get; set; }

    /// <summary>
    /// Gets or sets the quality.
    /// </summary>
    [JsonPropertyName("quality")]
    public string? Quality { get; set; }

    /// <summary>
    /// Gets or sets the indexer name.
    /// </summary>
    [JsonPropertyName("indexerName")]
    public string? IndexerName { get; set; }

    /// <summary>
    /// Gets or sets the date added.
    /// </summary>
    [JsonPropertyName("addedAt")]
    public DateTime AddedAt { get; set; }

    /// <summary>
    /// Gets or sets the date completed.
    /// </summary>
    [JsonPropertyName("completedAt")]
    public DateTime? CompletedAt { get; set; }

    /// <summary>
    /// Gets or sets the date imported.
    /// </summary>
    [JsonPropertyName("importedAt")]
    public DateTime? ImportedAt { get; set; }

    /// <summary>
    /// Gets or sets the error message.
    /// </summary>
    [JsonPropertyName("errorMessage")]
    public string? ErrorMessage { get; set; }

    /// <summary>
    /// Gets the formatted size string.
    /// </summary>
    [JsonPropertyName("formattedSize")]
    public string FormattedSize => FormatSize(TotalSize);

    /// <summary>
    /// Gets the formatted download speed string.
    /// </summary>
    [JsonPropertyName("formattedSpeed")]
    public string FormattedSpeed => FormatSize(DownloadSpeed) + "/s";

    /// <summary>
    /// Gets the episode code (e.g., "S01E05").
    /// </summary>
    [JsonPropertyName("episodeCode")]
    public string? EpisodeCode => SeasonNumber.HasValue && EpisodeNumber.HasValue
        ? $"S{SeasonNumber:D2}E{EpisodeNumber:D2}"
        : null;

    /// <summary>
    /// Creates a DTO from an entity.
    /// </summary>
    /// <param name="entity">The entity.</param>
    /// <returns>The DTO.</returns>
    public static DownloadDto FromEntity(TorrentDownload entity)
    {
        return new DownloadDto
        {
            Id = entity.Id,
            TorrentHash = entity.TorrentHash,
            Name = entity.Name,
            MediaType = entity.MediaType.ToString(),
            SeriesId = entity.SeriesId,
            SeriesName = entity.SeriesName,
            SeasonNumber = entity.SeasonNumber,
            EpisodeNumber = entity.EpisodeNumber,
            MovieId = entity.MovieId,
            MovieName = entity.MovieName,
            State = entity.State.ToString(),
            Progress = entity.Progress,
            TotalSize = entity.TotalSize,
            DownloadedSize = entity.DownloadedSize,
            DownloadSpeed = entity.DownloadSpeed,
            UploadSpeed = entity.UploadSpeed,
            Seeders = entity.Seeders,
            Leechers = entity.Leechers,
            Eta = entity.Eta,
            Quality = entity.Quality,
            IndexerName = entity.IndexerName,
            AddedAt = entity.AddedAt,
            CompletedAt = entity.CompletedAt,
            ImportedAt = entity.ImportedAt,
            ErrorMessage = entity.ErrorMessage
        };
    }

    private static string FormatSize(long bytes)
    {
        string[] sizes = { "B", "KB", "MB", "GB", "TB" };
        double len = bytes;
        int order = 0;
        while (len >= 1024 && order < sizes.Length - 1)
        {
            order++;
            len /= 1024;
        }

        return $"{len:0.##} {sizes[order]}";
    }
}
