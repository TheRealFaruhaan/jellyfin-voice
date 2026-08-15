using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Server.MediaAcquisition.Configuration;
using Jellyfin.Server.MediaAcquisition.QBittorrent.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Jellyfin.Server.MediaAcquisition.QBittorrent;

/// <summary>
/// Client for interacting with qBittorrent Web API.
/// </summary>
public class QBittorrentClient : IQBittorrentClient, IDisposable
{
    private readonly HttpClient _httpClient;
    private readonly ILogger<QBittorrentClient> _logger;
    private readonly MediaAcquisitionOptions _options;
    private readonly SemaphoreSlim _loginLock = new(1, 1);
    private readonly CookieContainer? _cookieContainer;
    private bool _isAuthenticated;
    private DateTime _lastLoginAttempt = DateTime.MinValue;
    private bool _disposed;

    /// <summary>
    /// Initializes a new instance of the <see cref="QBittorrentClient"/> class.
    /// </summary>
    /// <param name="httpClient">The HTTP client.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="options">The configuration options.</param>
    /// <param name="cookieContainer">The cookie container backing <paramref name="httpClient"/>, used to clear expired sessions.</param>
    public QBittorrentClient(
        HttpClient httpClient,
        ILogger<QBittorrentClient> logger,
        IOptions<MediaAcquisitionOptions> options,
        CookieContainer? cookieContainer = null)
    {
        _httpClient = httpClient;
        _logger = logger;
        _options = options.Value;
        _cookieContainer = cookieContainer;

        _httpClient.BaseAddress = new Uri(_options.QBittorrentUrl.TrimEnd('/') + "/api/v2/");
        _httpClient.Timeout = TimeSpan.FromSeconds(30);
    }

    /// <inheritdoc />
    public Task<bool> LoginAsync(CancellationToken cancellationToken = default)
        => LoginAsync(cancellationToken, force: false);

    private async Task<bool> LoginAsync(CancellationToken cancellationToken, bool force)
    {
        await _loginLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // Rate limit login attempts. A forced login follows a rejected session, where
            // backing off would just keep reusing the dead cookie.
            if (!force && DateTime.UtcNow - _lastLoginAttempt < TimeSpan.FromSeconds(5))
            {
                return _isAuthenticated;
            }

            _lastLoginAttempt = DateTime.UtcNow;

            // Drop the stale session cookie so qBittorrent issues a fresh SID.
            if (force && _cookieContainer != null)
            {
                foreach (Cookie cookie in _cookieContainer.GetCookies(_httpClient.BaseAddress!))
                {
                    cookie.Expired = true;
                }
            }

            var content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["username"] = _options.QBittorrentUsername,
                ["password"] = _options.QBittorrentPassword
            });

            var response = await _httpClient.PostAsync("auth/login", content, cancellationToken).ConfigureAwait(false);
            var responseText = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

            _isAuthenticated = response.IsSuccessStatusCode && responseText.Contains("Ok", StringComparison.OrdinalIgnoreCase);

            if (_isAuthenticated)
            {
                _logger.LogInformation("Successfully authenticated with qBittorrent");
            }
            else
            {
                _logger.LogWarning("Failed to authenticate with qBittorrent: {Response}", responseText);
            }

            return _isAuthenticated;
        }
        finally
        {
            _loginLock.Release();
        }
    }

    /// <inheritdoc />
    public async Task<string> GetVersionAsync(CancellationToken cancellationToken = default)
    {
        using var response = await SendAuthenticatedAsync(
            () => _httpClient.GetAsync("app/version", cancellationToken),
            cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        return await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<QBittorrentTorrent>> GetTorrentsAsync(string? category = null, CancellationToken cancellationToken = default)
    {
        var url = "torrents/info";
        if (!string.IsNullOrEmpty(category))
        {
            url += $"?category={Uri.EscapeDataString(category)}";
        }

        using var response = await SendAuthenticatedAsync(
            () => _httpClient.GetAsync(url, cancellationToken),
            cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        var torrents = JsonSerializer.Deserialize<List<QBittorrentTorrent>>(json);

        return torrents ?? new List<QBittorrentTorrent>();
    }

    /// <inheritdoc />
    public async Task<QBittorrentTorrent?> GetTorrentAsync(string hash, CancellationToken cancellationToken = default)
    {
        var torrents = await GetTorrentsAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
        return torrents.FirstOrDefault(t => t.Hash.Equals(hash, StringComparison.OrdinalIgnoreCase));
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<QBittorrentFile>> GetTorrentFilesAsync(string hash, CancellationToken cancellationToken = default)
    {
        using var response = await SendAuthenticatedAsync(
            () => _httpClient.GetAsync($"torrents/files?hash={Uri.EscapeDataString(hash)}", cancellationToken),
            cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        var files = JsonSerializer.Deserialize<List<QBittorrentFile>>(json);

        return files ?? new List<QBittorrentFile>();
    }

    /// <inheritdoc />
    public async Task<bool> AddTorrentAsync(string magnetLink, string? savePath = null, string? category = null, CancellationToken cancellationToken = default)
    {
        var formData = new Dictionary<string, string>
        {
            ["urls"] = magnetLink
        };

        if (!string.IsNullOrEmpty(savePath))
        {
            formData["savepath"] = savePath;
        }

        if (!string.IsNullOrEmpty(category))
        {
            formData["category"] = category;
        }

        using var response = await SendAuthenticatedAsync(
            () => _httpClient.PostAsync("torrents/add", new FormUrlEncodedContent(formData), cancellationToken),
            cancellationToken).ConfigureAwait(false);

        if (response.IsSuccessStatusCode)
        {
            _logger.LogInformation("Successfully added torrent: {MagnetLink}", magnetLink.Substring(0, Math.Min(100, magnetLink.Length)));
            return true;
        }

        var errorText = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        _logger.LogWarning("Failed to add torrent: {Error}", errorText);
        return false;
    }

    /// <inheritdoc />
    public async Task PauseTorrentAsync(string hash, CancellationToken cancellationToken = default)
    {
        using var response = await SendAuthenticatedAsync(
            () => _httpClient.PostAsync(
                "torrents/pause",
                new FormUrlEncodedContent(new Dictionary<string, string> { ["hashes"] = hash }),
                cancellationToken),
            cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        _logger.LogDebug("Paused torrent: {Hash}", hash);
    }

    /// <inheritdoc />
    public async Task ResumeTorrentAsync(string hash, CancellationToken cancellationToken = default)
    {
        using var response = await SendAuthenticatedAsync(
            () => _httpClient.PostAsync(
                "torrents/resume",
                new FormUrlEncodedContent(new Dictionary<string, string> { ["hashes"] = hash }),
                cancellationToken),
            cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        _logger.LogDebug("Resumed torrent: {Hash}", hash);
    }

    /// <inheritdoc />
    public async Task DeleteTorrentAsync(string hash, bool deleteFiles = false, CancellationToken cancellationToken = default)
    {
        using var response = await SendAuthenticatedAsync(
            () => _httpClient.PostAsync(
                "torrents/delete",
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["hashes"] = hash,
                    ["deleteFiles"] = deleteFiles.ToString().ToLowerInvariant()
                }),
                cancellationToken),
            cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        _logger.LogInformation("Deleted torrent: {Hash}, deleteFiles: {DeleteFiles}", hash, deleteFiles);
    }

    /// <inheritdoc />
    public async Task SetCategoryAsync(string hash, string category, CancellationToken cancellationToken = default)
    {
        using var response = await SendAuthenticatedAsync(
            () => _httpClient.PostAsync(
                "torrents/setCategory",
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["hashes"] = hash,
                    ["category"] = category
                }),
                cancellationToken),
            cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
    }

    /// <inheritdoc />
    public async Task CreateCategoryAsync(string category, string? savePath = null, CancellationToken cancellationToken = default)
    {
        var formData = new Dictionary<string, string>
        {
            ["category"] = category
        };

        if (!string.IsNullOrEmpty(savePath))
        {
            formData["savePath"] = savePath;
        }

        // SendAuthenticatedAsync re-authenticates first if the session lapsed, so a 403 that
        // survives the retry is a genuine path/permission problem rather than a dead cookie.
        using var response = await SendAuthenticatedAsync(
            () => _httpClient.PostAsync("torrents/createCategory", new FormUrlEncodedContent(formData), cancellationToken),
            cancellationToken).ConfigureAwait(false);

        // This endpoint returns 409 if category already exists, which is fine
        if (response.StatusCode != HttpStatusCode.Conflict)
        {
            if (response.StatusCode == HttpStatusCode.Forbidden)
            {
                _logger.LogWarning(
                    "qBittorrent returned 403 Forbidden when trying to create category '{Category}' with save path '{SavePath}'. " +
                    "This may be due to invalid path, permissions, or qBittorrent settings. Continuing without category creation.",
                    category, savePath);
                return; // Don't fail the download, just log the warning
            }

            response.EnsureSuccessStatusCode();
        }
    }

    /// <inheritdoc />
    public async Task<bool> IsConnectedAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            // Force a fresh login attempt to verify connection is still alive
            var loginSuccess = await LoginAsync(cancellationToken, force: true).ConfigureAwait(false);
            if (!loginSuccess)
            {
                _logger.LogWarning("qBittorrent connection check failed: login unsuccessful");
                return false;
            }

            using var response = await _httpClient.GetAsync("app/version", cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("qBittorrent version check failed with status {StatusCode}", response.StatusCode);
                _isAuthenticated = false;
                return false;
            }

            var version = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            _logger.LogDebug("qBittorrent connection check successful, version: {Version}", version);
            return !string.IsNullOrEmpty(version);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "qBittorrent connection check failed with exception");
            _isAuthenticated = false;
            return false;
        }
    }

    private async Task EnsureAuthenticatedAsync(CancellationToken cancellationToken)
    {
        if (!_isAuthenticated)
        {
            var success = await LoginAsync(cancellationToken).ConfigureAwait(false);
            if (!success)
            {
                throw new InvalidOperationException("Failed to authenticate with qBittorrent");
            }
        }
    }

    /// <summary>
    /// Issues an authenticated request, transparently re-authenticating once if qBittorrent
    /// rejects the session. qBittorrent expires its SID cookie after a period of inactivity,
    /// so a long-lived client will otherwise keep sending a dead cookie and every call fails
    /// with 403 until the process is restarted.
    /// </summary>
    /// <param name="requestFactory">Creates the request. Called again for the retry.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The response.</returns>
    private async Task<HttpResponseMessage> SendAuthenticatedAsync(
        Func<Task<HttpResponseMessage>> requestFactory,
        CancellationToken cancellationToken)
    {
        await EnsureAuthenticatedAsync(cancellationToken).ConfigureAwait(false);

        var response = await requestFactory().ConfigureAwait(false);
        if (response.StatusCode != HttpStatusCode.Forbidden)
        {
            return response;
        }

        _logger.LogInformation("qBittorrent session rejected (403), re-authenticating");
        response.Dispose();

        _isAuthenticated = false;
        var success = await LoginAsync(cancellationToken, force: true).ConfigureAwait(false);
        if (!success)
        {
            throw new InvalidOperationException("Failed to re-authenticate with qBittorrent");
        }

        return await requestFactory().ConfigureAwait(false);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Releases unmanaged and optionally managed resources.
    /// </summary>
    /// <param name="disposing">True to release both managed and unmanaged resources.</param>
    protected virtual void Dispose(bool disposing)
    {
        if (_disposed)
        {
            return;
        }

        if (disposing)
        {
            _loginLock.Dispose();
        }

        _disposed = true;
    }
}
