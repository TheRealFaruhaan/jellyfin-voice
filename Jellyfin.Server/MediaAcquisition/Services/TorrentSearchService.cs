using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Server.MediaAcquisition.Configuration;
using Jellyfin.Server.MediaAcquisition.Indexers;
using Jellyfin.Server.MediaAcquisition.Utils;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Jellyfin.Server.MediaAcquisition.Services;

/// <summary>
/// Service for searching torrents across configured indexers.
/// </summary>
public class TorrentSearchService : ITorrentSearchService
{
    private readonly IEnumerable<ITorrentIndexer> _indexers;
    private readonly ILibraryManager _libraryManager;
    private readonly ILogger<TorrentSearchService> _logger;
    private readonly MediaAcquisitionOptions _options;

    /// <summary>
    /// Initializes a new instance of the <see cref="TorrentSearchService"/> class.
    /// </summary>
    /// <param name="indexers">The configured indexers.</param>
    /// <param name="libraryManager">The library manager.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="options">The configuration options.</param>
    public TorrentSearchService(
        IEnumerable<ITorrentIndexer> indexers,
        ILibraryManager libraryManager,
        ILogger<TorrentSearchService> logger,
        IOptions<MediaAcquisitionOptions> options)
    {
        _indexers = indexers;
        _libraryManager = libraryManager;
        _logger = logger;
        _options = options.Value;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<TorrentSearchResult>> SearchEpisodeAsync(
        Guid seriesId,
        int seasonNumber,
        int episodeNumber,
        CancellationToken cancellationToken = default)
    {
        var series = _libraryManager.GetItemById(seriesId) as Series;
        if (series == null)
        {
            _logger.LogWarning("Series not found: {SeriesId}", seriesId);
            return Array.Empty<TorrentSearchResult>();
        }

        var seriesName = series.Name;
        var providerIds = series.ProviderIds.ToDictionary(x => x.Key, x => x.Value);

        _logger.LogInformation(
            "Searching for episode: {Series} S{Season:D2}E{Episode:D2}",
            seriesName, seasonNumber, episodeNumber);

        var allResults = new List<TorrentSearchResult>();
        var enabledIndexers = _indexers.Where(i => i.IsEnabled).OrderBy(i => i.Priority);

        var searchTasks = enabledIndexers.Select(async indexer =>
        {
            try
            {
                var results = await indexer.SearchEpisodeAsync(
                    seriesName,
                    seasonNumber,
                    episodeNumber,
                    providerIds,
                    cancellationToken).ConfigureAwait(false);

                return results.ToList();
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to search indexer {Indexer}", indexer.Name);
                return new List<TorrentSearchResult>();
            }
        });

        var results = await Task.WhenAll(searchTasks).ConfigureAwait(false);

        foreach (var resultSet in results)
        {
            allResults.AddRange(resultSet);
        }

        // Sort by seeders (descending) and remove duplicates by info hash
        var sortedResults = DeduplicateAndSort(allResults);

        _logger.LogInformation(
            "Found {Count} unique results for {Series} S{Season:D2}E{Episode:D2}",
            sortedResults.Count, seriesName, seasonNumber, episodeNumber);

        return sortedResults;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<TorrentSearchResult>> SearchMovieAsync(
        Guid movieId,
        CancellationToken cancellationToken = default)
    {
        var movie = _libraryManager.GetItemById(movieId) as Movie;
        if (movie == null)
        {
            _logger.LogWarning("Movie not found: {MovieId}", movieId);
            return Array.Empty<TorrentSearchResult>();
        }

        var movieName = movie.Name;
        var year = movie.ProductionYear;
        var providerIds = movie.ProviderIds.ToDictionary(x => x.Key, x => x.Value);

        _logger.LogInformation("Searching for movie: {Movie} ({Year})", movieName, year);

        var allResults = new List<TorrentSearchResult>();
        var enabledIndexers = _indexers.Where(i => i.IsEnabled).OrderBy(i => i.Priority);

        var searchTasks = enabledIndexers.Select(async indexer =>
        {
            try
            {
                var results = await indexer.SearchMovieAsync(
                    movieName,
                    year,
                    providerIds,
                    cancellationToken).ConfigureAwait(false);

                return results.ToList();
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to search indexer {Indexer}", indexer.Name);
                return new List<TorrentSearchResult>();
            }
        });

        var results = await Task.WhenAll(searchTasks).ConfigureAwait(false);

        foreach (var resultSet in results)
        {
            allResults.AddRange(resultSet);
        }

        // Sort by seeders (descending) and remove duplicates
        var sortedResults = DeduplicateAndSort(allResults);

        _logger.LogInformation("Found {Count} unique results for {Movie}", sortedResults.Count, movieName);

        return sortedResults;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<TorrentSearchResult>> SearchMovieByNameAsync(
        string movieName,
        int? year = null,
        CancellationToken cancellationToken = default)
    {
        _logger.LogInformation("Searching for movie by name: {Movie} ({Year})", movieName, year);

        var allResults = new List<TorrentSearchResult>();
        var enabledIndexers = _indexers.Where(i => i.IsEnabled).OrderBy(i => i.Priority);

        var searchTasks = enabledIndexers.Select(async indexer =>
        {
            try
            {
                var results = await indexer.SearchMovieAsync(
                    movieName,
                    year,
                    null,
                    cancellationToken).ConfigureAwait(false);

                return results.ToList();
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to search indexer {Indexer}", indexer.Name);
                return new List<TorrentSearchResult>();
            }
        });

        var results = await Task.WhenAll(searchTasks).ConfigureAwait(false);

        foreach (var resultSet in results)
        {
            allResults.AddRange(resultSet);
        }

        return DeduplicateAndSort(allResults);
    }

    /// <inheritdoc />
    public async Task<IDictionary<string, bool>> TestIndexersAsync(CancellationToken cancellationToken = default)
    {
        var results = new Dictionary<string, bool>();

        foreach (var indexer in _indexers)
        {
            try
            {
                var isConnected = await indexer.TestConnectionAsync(cancellationToken).ConfigureAwait(false);
                results[indexer.Name] = isConnected;
            }
            catch
            {
                results[indexer.Name] = false;
            }
        }

        return results;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<TorrentSearchResult>> SearchSeasonByNameAsync(
        string seriesName,
        int seasonNumber,
        IDictionary<string, string>? providerIds = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(seriesName))
        {
            return Array.Empty<TorrentSearchResult>();
        }

        _logger.LogInformation("Searching for season: {Series} Season {Season}", seriesName, seasonNumber);

        var patterns = SearchPatternGenerator.GenerateSeasonPatterns(seriesName, seasonNumber);
        return await SearchByPatternsAsync(patterns, "tv", cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<TorrentSearchResult>> SearchEpisodeByNameAsync(
        string seriesName,
        int seasonNumber,
        int episodeNumber,
        IDictionary<string, string>? providerIds = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(seriesName))
        {
            return Array.Empty<TorrentSearchResult>();
        }

        _logger.LogInformation(
            "Searching for episode by name: {Series} S{Season:D2}E{Episode:D2}",
            seriesName, seasonNumber, episodeNumber);

        var patterns = SearchPatternGenerator.GenerateEpisodePatterns(seriesName, seasonNumber, episodeNumber);
        return await SearchByPatternsAsync(patterns, "tv", cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<TorrentSearchResult>> SearchByQueryAsync(
        string query,
        string category = "movie",
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return Array.Empty<TorrentSearchResult>();
        }

        _logger.LogInformation("Searching with custom query: {Query} (category: {Category})", query, category);

        var allResults = new List<TorrentSearchResult>();
        var enabledIndexers = _indexers.Where(i => i.IsEnabled).OrderBy(i => i.Priority);

        var searchTasks = enabledIndexers.Select(async indexer =>
        {
            try
            {
                var results = await indexer.SearchByQueryAsync(query, category, cancellationToken).ConfigureAwait(false);
                return results.ToList();
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to search indexer {Indexer} with query", indexer.Name);
                return new List<TorrentSearchResult>();
            }
        });

        var results = await Task.WhenAll(searchTasks).ConfigureAwait(false);

        foreach (var resultSet in results)
        {
            allResults.AddRange(resultSet);
        }

        return DeduplicateAndSort(allResults);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<TorrentSearchResult>> SearchByPatternsAsync(
        IEnumerable<string> patterns,
        string category = "movie",
        CancellationToken cancellationToken = default)
    {
        var patternList = patterns
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (patternList.Count == 0)
        {
            return Array.Empty<TorrentSearchResult>();
        }

        _logger.LogDebug("Searching with {Count} patterns: {Patterns}", patternList.Count, string.Join(", ", patternList));

        // Patterns are searched concurrently. Run sequentially, a single slow aggregator
        // multiplies its latency by the pattern count and the request outlives any sane
        // proxy timeout.
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        budget.CancelAfter(TimeSpan.FromSeconds(Math.Max(5, _options.SearchTimeoutSeconds)));

        using var throttle = new SemaphoreSlim(Math.Max(1, _options.MaxConcurrentSearches));

        var searchTasks = patternList.Select(async pattern =>
        {
            await throttle.WaitAsync(budget.Token).ConfigureAwait(false);
            try
            {
                return await SearchByQueryAsync(pattern, category, budget.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return (IReadOnlyList<TorrentSearchResult>)Array.Empty<TorrentSearchResult>();
            }
            finally
            {
                throttle.Release();
            }
        });

        IReadOnlyList<TorrentSearchResult>[] results;
        try
        {
            results = await Task.WhenAll(searchTasks).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(
                "Search budget of {Budget}s exhausted for patterns: {Patterns}",
                _options.SearchTimeoutSeconds,
                string.Join(", ", patternList));
            return Array.Empty<TorrentSearchResult>();
        }

        var allResults = new List<TorrentSearchResult>();
        foreach (var resultSet in results)
        {
            allResults.AddRange(resultSet);
        }

        return DeduplicateAndSort(allResults);
    }

    private static IReadOnlyList<TorrentSearchResult> DeduplicateAndSort(List<TorrentSearchResult> results)
    {
        // Falling back to the title matters: results with neither hash nor magnet would all
        // share a null key and collapse into a single entry.
        return results
            .GroupBy(
                r => FirstNonEmpty(r.InfoHash, r.MagnetLink, r.Title),
                StringComparer.OrdinalIgnoreCase)
            .Select(g => g.OrderByDescending(r => r.Seeders).First())
            .OrderByDescending(r => r.Seeders)
            .ToList();
    }

    private static string FirstNonEmpty(params string?[] values)
    {
        foreach (var value in values)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                return value;
            }
        }

        return string.Empty;
    }
}
