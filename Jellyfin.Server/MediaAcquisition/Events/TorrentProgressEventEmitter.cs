using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Extensions;
using Jellyfin.Server.MediaAcquisition.Data.Entities;
using MediaBrowser.Controller.Session;
using MediaBrowser.Model.Session;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Server.MediaAcquisition.Events;

/// <summary>
/// Emits torrent progress events via WebSocket.
/// </summary>
public class TorrentProgressEventEmitter : ITorrentProgressEventEmitter
{
    private readonly ISessionManager _sessionManager;
    private readonly ILogger<TorrentProgressEventEmitter> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="TorrentProgressEventEmitter"/> class.
    /// </summary>
    /// <param name="sessionManager">The session manager.</param>
    /// <param name="logger">The logger.</param>
    public TorrentProgressEventEmitter(
        ISessionManager sessionManager,
        ILogger<TorrentProgressEventEmitter> logger)
    {
        _sessionManager = sessionManager;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task EmitProgressUpdateAsync(TorrentDownload download, CancellationToken cancellationToken = default)
    {
        try
        {
            var progressData = new TorrentProgressUpdate
            {
                Id = download.Id,
                TorrentHash = download.TorrentHash,
                Name = download.Name,
                MediaType = download.MediaType.ToString(),
                SeriesId = download.SeriesId,
                SeriesName = download.SeriesName,
                SeasonNumber = download.SeasonNumber,
                EpisodeNumber = download.EpisodeNumber,
                MovieId = download.MovieId,
                MovieName = download.MovieName,
                State = download.State.ToString(),
                Progress = download.Progress,
                TotalSize = download.TotalSize,
                DownloadedSize = download.DownloadedSize,
                DownloadSpeed = download.DownloadSpeed,
                UploadSpeed = download.UploadSpeed,
                Seeders = download.Seeders,
                Leechers = download.Leechers,
                Eta = download.Eta,
                Quality = download.Quality,
                ErrorMessage = download.ErrorMessage
            };

            // Send to all admin sessions, plus the user who requested the download so
            // non-admin requesters also get live progress.
            await _sessionManager.SendMessageToAdminSessions(
                SessionMessageType.TorrentProgress,
                progressData,
                cancellationToken).ConfigureAwait(false);

            if (!download.InitiatedByUserId.IsEmpty())
            {
                await _sessionManager.SendMessageToUserSessions(
                    new List<Guid> { download.InitiatedByUserId },
                    SessionMessageType.TorrentProgress,
                    progressData,
                    cancellationToken).ConfigureAwait(false);
            }

            _logger.LogDebug("Emitted progress update for {Name}: {Progress:F1}%", download.Name, download.Progress);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to emit progress update for {Name}", download.Name);
        }
    }
}

/// <summary>
/// Data structure for torrent progress WebSocket updates.
/// </summary>
public class TorrentProgressUpdate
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
    /// Gets or sets the error message.
    /// </summary>
    [JsonPropertyName("errorMessage")]
    public string? ErrorMessage { get; set; }
}
