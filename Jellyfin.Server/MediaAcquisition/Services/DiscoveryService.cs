using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Server.MediaAcquisition.Configuration;
using Jellyfin.Server.MediaAcquisition.Data;
using Jellyfin.Server.MediaAcquisition.Models;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TMDbLib.Client;
using TMDbLib.Objects.General;
using TMDbLib.Objects.Search;
using TMDbLib.Objects.Trending;
using TMDbLib.Objects.TvShows;

namespace Jellyfin.Server.MediaAcquisition.Services;

/// <summary>
/// Service for discovering movies and TV shows from TMDB.
/// </summary>
public class DiscoveryService : IDiscoveryService, IDisposable
{
    private const string TmdbImageBaseUrl = "https://image.tmdb.org/t/p/";
    private const int CacheDurationMinutes = 30;

    private readonly IMemoryCache _cache;
    private readonly ILogger<DiscoveryService> _logger;
    private readonly MediaAcquisitionOptions _options;
    private readonly TMDbClient? _tmdbClient;
    private readonly IDiscoveryFavoriteRepository _favoriteRepository;
    private readonly bool _isConfigured;
    private bool _disposed;

    /// <summary>
    /// Initializes a new instance of the <see cref="DiscoveryService"/> class.
    /// </summary>
    /// <param name="cache">The memory cache.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="options">The configuration options.</param>
    /// <param name="favoriteRepository">The favorites repository.</param>
    public DiscoveryService(
        IMemoryCache cache,
        ILogger<DiscoveryService> logger,
        IOptions<MediaAcquisitionOptions> options,
        IDiscoveryFavoriteRepository favoriteRepository)
    {
        _cache = cache;
        _logger = logger;
        _options = options.Value;
        _favoriteRepository = favoriteRepository;

        if (string.IsNullOrEmpty(_options.TmdbApiKey))
        {
            _logger.LogWarning("TMDB API key is not configured. Discovery features will not work. Please set 'TmdbApiKey' in MediaAcquisition configuration section.");
            _isConfigured = false;
            _tmdbClient = null;
        }
        else
        {
            _tmdbClient = new TMDbClient(_options.TmdbApiKey);
            _isConfigured = true;
            _logger.LogInformation("TMDB client initialized successfully");
        }
    }

    private DiscoveryPagedResultDto<T> GetNotConfiguredResult<T>()
    {
        _logger.LogWarning("Discovery feature requested but TMDB API key is not configured");
        return new DiscoveryPagedResultDto<T>();
    }

    /// <inheritdoc />
    public async Task<DiscoveryPagedResultDto<DiscoveryMovieDto>> GetTrendingMoviesAsync(int page = 1, Guid userId = default, CancellationToken cancellationToken = default)
    {
        if (!_isConfigured || _tmdbClient == null)
        {
            return GetNotConfiguredResult<DiscoveryMovieDto>();
        }

        var cacheKey = $"trending-movies-{page}-{_options.TmdbLanguage}";

        if (_cache.TryGetValue(cacheKey, out DiscoveryPagedResultDto<DiscoveryMovieDto>? cached) && cached != null)
        {
            // Create a copy of the cached results to avoid mutating the cache
            var moviesCopy = cached.Results.Select(m => new DiscoveryMovieDto
            {
                Id = m.Id,
                Title = m.Title,
                OriginalTitle = m.OriginalTitle,
                Overview = m.Overview,
                PosterPath = m.PosterPath,
                BackdropPath = m.BackdropPath,
                ReleaseDate = m.ReleaseDate,
                ReleaseYear = m.ReleaseYear,
                VoteAverage = m.VoteAverage,
                VoteCount = m.VoteCount,
                Genres = m.Genres != null ? new List<string>(m.Genres) : new List<string>(),
                Runtime = m.Runtime,
                ImdbId = m.ImdbId,
                Tagline = m.Tagline,
                Status = m.Status,
                ExistsInLibrary = m.ExistsInLibrary,
                JellyfinItemId = m.JellyfinItemId,
                IsFavorite = false // Will be populated
            }).ToList();

            var result = new DiscoveryPagedResultDto<DiscoveryMovieDto>
            {
                Page = cached.Page,
                TotalPages = cached.TotalPages,
                TotalResults = cached.TotalResults,
                Results = await PopulateMovieFavoritesAsync(moviesCopy, userId, cancellationToken).ConfigureAwait(false)
            };
            return result;
        }

        try
        {
            var result = await _tmdbClient.GetTrendingMoviesAsync(TimeWindow.Week, page, _options.TmdbLanguage, cancellationToken).ConfigureAwait(false);

            var movies = result?.Results?.Select(MapToMovieDto).ToList() ?? new List<DiscoveryMovieDto>();
            var dto = new DiscoveryPagedResultDto<DiscoveryMovieDto>
            {
                Page = result?.Page ?? page,
                TotalPages = result?.TotalPages ?? 0,
                TotalResults = result?.TotalResults ?? 0,
                Results = await PopulateMovieFavoritesAsync(movies, userId, cancellationToken).ConfigureAwait(false)
            };

            // Cache without favorites
            var cacheDto = new DiscoveryPagedResultDto<DiscoveryMovieDto>
            {
                Page = dto.Page,
                TotalPages = dto.TotalPages,
                TotalResults = dto.TotalResults,
                Results = movies
            };
            _cache.Set(cacheKey, cacheDto, TimeSpan.FromMinutes(CacheDurationMinutes));

            return dto;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error fetching trending movies from TMDB");
            return new DiscoveryPagedResultDto<DiscoveryMovieDto>();
        }
    }

    /// <inheritdoc />
    public async Task<DiscoveryPagedResultDto<DiscoveryMovieDto>> GetPopularMoviesAsync(int page = 1, Guid userId = default, CancellationToken cancellationToken = default)
    {
        if (!_isConfigured || _tmdbClient == null)
        {
            return GetNotConfiguredResult<DiscoveryMovieDto>();
        }

        var cacheKey = $"popular-movies-{page}-{_options.TmdbLanguage}";

        if (_cache.TryGetValue(cacheKey, out DiscoveryPagedResultDto<DiscoveryMovieDto>? cached) && cached != null)
        {
            // Create a copy of the cached results to avoid mutating the cache
            var moviesCopy = cached.Results.Select(m => new DiscoveryMovieDto
            {
                Id = m.Id,
                Title = m.Title,
                OriginalTitle = m.OriginalTitle,
                Overview = m.Overview,
                PosterPath = m.PosterPath,
                BackdropPath = m.BackdropPath,
                ReleaseDate = m.ReleaseDate,
                ReleaseYear = m.ReleaseYear,
                VoteAverage = m.VoteAverage,
                VoteCount = m.VoteCount,
                Genres = m.Genres != null ? new List<string>(m.Genres) : new List<string>(),
                Runtime = m.Runtime,
                ImdbId = m.ImdbId,
                Tagline = m.Tagline,
                Status = m.Status,
                ExistsInLibrary = m.ExistsInLibrary,
                JellyfinItemId = m.JellyfinItemId,
                IsFavorite = false // Will be populated
            }).ToList();

            return new DiscoveryPagedResultDto<DiscoveryMovieDto>
            {
                Page = cached.Page,
                TotalPages = cached.TotalPages,
                TotalResults = cached.TotalResults,
                Results = await PopulateMovieFavoritesAsync(moviesCopy, userId, cancellationToken).ConfigureAwait(false)
            };
        }

        try
        {
            var result = await _tmdbClient.GetMoviePopularListAsync(_options.TmdbLanguage, page, null, cancellationToken).ConfigureAwait(false);

            var movies = result?.Results?.Select(MapToMovieDto).ToList() ?? new List<DiscoveryMovieDto>();
            var dto = new DiscoveryPagedResultDto<DiscoveryMovieDto>
            {
                Page = result?.Page ?? page,
                TotalPages = result?.TotalPages ?? 0,
                TotalResults = result?.TotalResults ?? 0,
                Results = await PopulateMovieFavoritesAsync(movies, userId, cancellationToken).ConfigureAwait(false)
            };

            var cacheDto = new DiscoveryPagedResultDto<DiscoveryMovieDto>
            {
                Page = dto.Page,
                TotalPages = dto.TotalPages,
                TotalResults = dto.TotalResults,
                Results = movies
            };
            _cache.Set(cacheKey, cacheDto, TimeSpan.FromMinutes(CacheDurationMinutes));
            return dto;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error fetching popular movies from TMDB");
            return new DiscoveryPagedResultDto<DiscoveryMovieDto>();
        }
    }

    /// <inheritdoc />
    public async Task<DiscoveryPagedResultDto<DiscoveryMovieDto>> SearchMoviesAsync(string query, int? year = null, int page = 1, Guid userId = default, CancellationToken cancellationToken = default)
    {
        if (!_isConfigured || _tmdbClient == null)
        {
            return GetNotConfiguredResult<DiscoveryMovieDto>();
        }

        if (string.IsNullOrWhiteSpace(query))
        {
            return new DiscoveryPagedResultDto<DiscoveryMovieDto>();
        }

        var cacheKey = $"search-movies-{query}-{year}-{page}-{_options.TmdbLanguage}";

        if (_cache.TryGetValue(cacheKey, out DiscoveryPagedResultDto<DiscoveryMovieDto>? cached) && cached != null)
        {
            // Create a copy of the cached results to avoid mutating the cache
            var moviesCopy = cached.Results.Select(m => new DiscoveryMovieDto
            {
                Id = m.Id,
                Title = m.Title,
                OriginalTitle = m.OriginalTitle,
                Overview = m.Overview,
                PosterPath = m.PosterPath,
                BackdropPath = m.BackdropPath,
                ReleaseDate = m.ReleaseDate,
                ReleaseYear = m.ReleaseYear,
                VoteAverage = m.VoteAverage,
                VoteCount = m.VoteCount,
                Genres = m.Genres != null ? new List<string>(m.Genres) : new List<string>(),
                Runtime = m.Runtime,
                ImdbId = m.ImdbId,
                Tagline = m.Tagline,
                Status = m.Status,
                ExistsInLibrary = m.ExistsInLibrary,
                JellyfinItemId = m.JellyfinItemId,
                IsFavorite = false // Will be populated
            }).ToList();

            return new DiscoveryPagedResultDto<DiscoveryMovieDto>
            {
                Page = cached.Page,
                TotalPages = cached.TotalPages,
                TotalResults = cached.TotalResults,
                Results = await PopulateMovieFavoritesAsync(moviesCopy, userId, cancellationToken).ConfigureAwait(false)
            };
        }

        try
        {
            var result = await _tmdbClient.SearchMovieAsync(query, page, false, year ?? 0, null, 0, cancellationToken).ConfigureAwait(false);

            var movies = result?.Results?.Select(MapToMovieDto).ToList() ?? new List<DiscoveryMovieDto>();
            var dto = new DiscoveryPagedResultDto<DiscoveryMovieDto>
            {
                Page = result?.Page ?? page,
                TotalPages = result?.TotalPages ?? 0,
                TotalResults = result?.TotalResults ?? 0,
                Results = await PopulateMovieFavoritesAsync(movies, userId, cancellationToken).ConfigureAwait(false)
            };

            var cacheDto = new DiscoveryPagedResultDto<DiscoveryMovieDto>
            {
                Page = dto.Page,
                TotalPages = dto.TotalPages,
                TotalResults = dto.TotalResults,
                Results = movies
            };
            _cache.Set(cacheKey, cacheDto, TimeSpan.FromMinutes(CacheDurationMinutes));
            return dto;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error searching movies on TMDB");
            return new DiscoveryPagedResultDto<DiscoveryMovieDto>();
        }
    }

    /// <inheritdoc />
    public async Task<DiscoveryMovieDto?> GetMovieDetailsAsync(int tmdbId, Guid userId = default, CancellationToken cancellationToken = default)
    {
        if (!_isConfigured || _tmdbClient == null)
        {
            _logger.LogWarning("GetMovieDetailsAsync requested but TMDB API key is not configured");
            return null;
        }

        var cacheKey = $"movie-details-{tmdbId}-{_options.TmdbLanguage}";

        if (_cache.TryGetValue(cacheKey, out DiscoveryMovieDto? cached) && cached != null)
        {
            // Create a copy of the cached result to avoid mutating the cache
            var movieCopy = new DiscoveryMovieDto
            {
                Id = cached.Id,
                Title = cached.Title,
                OriginalTitle = cached.OriginalTitle,
                Overview = cached.Overview,
                PosterPath = cached.PosterPath,
                BackdropPath = cached.BackdropPath,
                ReleaseDate = cached.ReleaseDate,
                ReleaseYear = cached.ReleaseYear,
                VoteAverage = cached.VoteAverage,
                VoteCount = cached.VoteCount,
                Genres = cached.Genres != null ? new List<string>(cached.Genres) : new List<string>(),
                Runtime = cached.Runtime,
                ImdbId = cached.ImdbId,
                Tagline = cached.Tagline,
                Status = cached.Status,
                ExistsInLibrary = cached.ExistsInLibrary,
                JellyfinItemId = cached.JellyfinItemId,
                IsFavorite = false // Will be populated
            };

            return await PopulateMovieFavoriteAsync(movieCopy, userId, cancellationToken).ConfigureAwait(false);
        }

        try
        {
            var movie = await _tmdbClient.GetMovieAsync(tmdbId, TMDbLib.Objects.Movies.MovieMethods.Undefined, cancellationToken).ConfigureAwait(false);

            if (movie == null)
            {
                return null;
            }

            var dto = new DiscoveryMovieDto
            {
                Id = movie.Id,
                Title = movie.Title ?? string.Empty,
                OriginalTitle = movie.OriginalTitle ?? string.Empty,
                Overview = movie.Overview ?? string.Empty,
                PosterPath = GetImageUrl(movie.PosterPath),
                BackdropPath = GetImageUrl(movie.BackdropPath, "w1280"),
                ReleaseDate = movie.ReleaseDate,
                ReleaseYear = movie.ReleaseDate?.Year,
                VoteAverage = movie.VoteAverage,
                VoteCount = movie.VoteCount,
                Genres = movie.Genres?.Select(g => g.Name ?? string.Empty).ToList() ?? new List<string>(),
                Runtime = movie.Runtime,
                ImdbId = movie.ImdbId,
                Tagline = movie.Tagline,
                Status = movie.Status
            };

            _cache.Set(cacheKey, dto, TimeSpan.FromMinutes(CacheDurationMinutes));
            return await PopulateMovieFavoriteAsync(dto, userId, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error fetching movie details from TMDB for ID {TmdbId}", tmdbId);
            return null;
        }
    }

    /// <inheritdoc />
    public async Task<DiscoveryPagedResultDto<DiscoveryTvShowDto>> GetTrendingTvShowsAsync(int page = 1, Guid userId = default, CancellationToken cancellationToken = default)
    {
        if (!_isConfigured || _tmdbClient == null)
        {
            return GetNotConfiguredResult<DiscoveryTvShowDto>();
        }

        var cacheKey = $"trending-tvshows-{page}-{_options.TmdbLanguage}";

        if (_cache.TryGetValue(cacheKey, out DiscoveryPagedResultDto<DiscoveryTvShowDto>? cached) && cached != null)
        {
            // Create a copy of the cached results to avoid mutating the cache
            var showsCopy = cached.Results.Select(s => new DiscoveryTvShowDto
            {
                Id = s.Id,
                Name = s.Name,
                OriginalName = s.OriginalName,
                Overview = s.Overview,
                PosterPath = s.PosterPath,
                BackdropPath = s.BackdropPath,
                FirstAirDate = s.FirstAirDate,
                FirstAirYear = s.FirstAirYear,
                VoteAverage = s.VoteAverage,
                VoteCount = s.VoteCount,
                Genres = s.Genres != null ? new List<string>(s.Genres) : new List<string>(),
                NumberOfSeasons = s.NumberOfSeasons,
                NumberOfEpisodes = s.NumberOfEpisodes,
                Status = s.Status,
                Seasons = s.Seasons != null ? new List<DiscoverySeasonDto>(s.Seasons) : new List<DiscoverySeasonDto>(),
                ExternalIds = s.ExternalIds,
                ExistsInLibrary = s.ExistsInLibrary,
                JellyfinItemId = s.JellyfinItemId,
                IsFavorite = false // Will be populated
            }).ToList();

            var result = new DiscoveryPagedResultDto<DiscoveryTvShowDto>
            {
                Page = cached.Page,
                TotalPages = cached.TotalPages,
                TotalResults = cached.TotalResults,
                Results = await PopulateTvShowFavoritesAsync(showsCopy, userId, cancellationToken).ConfigureAwait(false)
            };
            return result;
        }

        try
        {
            var result = await _tmdbClient.GetTrendingTvAsync(TimeWindow.Week, page, _options.TmdbLanguage, cancellationToken).ConfigureAwait(false);

            var shows = result?.Results?.Select(MapToTvShowDto).ToList() ?? new List<DiscoveryTvShowDto>();
            var dto = new DiscoveryPagedResultDto<DiscoveryTvShowDto>
            {
                Page = result?.Page ?? page,
                TotalPages = result?.TotalPages ?? 0,
                TotalResults = result?.TotalResults ?? 0,
                Results = await PopulateTvShowFavoritesAsync(shows, userId, cancellationToken).ConfigureAwait(false)
            };

            // Cache without favorites
            var cacheDto = new DiscoveryPagedResultDto<DiscoveryTvShowDto>
            {
                Page = dto.Page,
                TotalPages = dto.TotalPages,
                TotalResults = dto.TotalResults,
                Results = shows
            };
            _cache.Set(cacheKey, cacheDto, TimeSpan.FromMinutes(CacheDurationMinutes));

            return dto;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error fetching trending TV shows from TMDB");
            return new DiscoveryPagedResultDto<DiscoveryTvShowDto>();
        }
    }

    /// <inheritdoc />
    public async Task<DiscoveryPagedResultDto<DiscoveryTvShowDto>> GetPopularTvShowsAsync(int page = 1, Guid userId = default, CancellationToken cancellationToken = default)
    {
        if (!_isConfigured || _tmdbClient == null)
        {
            return GetNotConfiguredResult<DiscoveryTvShowDto>();
        }

        var cacheKey = $"popular-tvshows-{page}-{_options.TmdbLanguage}";

        if (_cache.TryGetValue(cacheKey, out DiscoveryPagedResultDto<DiscoveryTvShowDto>? cached) && cached != null)
        {
            // Create a copy of the cached results to avoid mutating the cache
            var showsCopy = cached.Results.Select(s => new DiscoveryTvShowDto
            {
                Id = s.Id,
                Name = s.Name,
                OriginalName = s.OriginalName,
                Overview = s.Overview,
                PosterPath = s.PosterPath,
                BackdropPath = s.BackdropPath,
                FirstAirDate = s.FirstAirDate,
                FirstAirYear = s.FirstAirYear,
                VoteAverage = s.VoteAverage,
                VoteCount = s.VoteCount,
                Genres = s.Genres != null ? new List<string>(s.Genres) : new List<string>(),
                NumberOfSeasons = s.NumberOfSeasons,
                NumberOfEpisodes = s.NumberOfEpisodes,
                Status = s.Status,
                Seasons = s.Seasons != null ? new List<DiscoverySeasonDto>(s.Seasons) : new List<DiscoverySeasonDto>(),
                ExternalIds = s.ExternalIds,
                ExistsInLibrary = s.ExistsInLibrary,
                JellyfinItemId = s.JellyfinItemId,
                IsFavorite = false // Will be populated
            }).ToList();

            return new DiscoveryPagedResultDto<DiscoveryTvShowDto>
            {
                Page = cached.Page,
                TotalPages = cached.TotalPages,
                TotalResults = cached.TotalResults,
                Results = await PopulateTvShowFavoritesAsync(showsCopy, userId, cancellationToken).ConfigureAwait(false)
            };
        }

        try
        {
            var result = await _tmdbClient.GetTvShowPopularAsync(page, _options.TmdbLanguage, cancellationToken).ConfigureAwait(false);

            var shows = result?.Results?.Select(MapToTvShowDto).ToList() ?? new List<DiscoveryTvShowDto>();
            var dto = new DiscoveryPagedResultDto<DiscoveryTvShowDto>
            {
                Page = result?.Page ?? page,
                TotalPages = result?.TotalPages ?? 0,
                TotalResults = result?.TotalResults ?? 0,
                Results = await PopulateTvShowFavoritesAsync(shows, userId, cancellationToken).ConfigureAwait(false)
            };

            var cacheDto = new DiscoveryPagedResultDto<DiscoveryTvShowDto>
            {
                Page = dto.Page,
                TotalPages = dto.TotalPages,
                TotalResults = dto.TotalResults,
                Results = shows
            };
            _cache.Set(cacheKey, cacheDto, TimeSpan.FromMinutes(CacheDurationMinutes));
            return dto;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error fetching popular TV shows from TMDB");
            return new DiscoveryPagedResultDto<DiscoveryTvShowDto>();
        }
    }

    /// <inheritdoc />
    public async Task<DiscoveryPagedResultDto<DiscoveryTvShowDto>> SearchTvShowsAsync(string query, int? year = null, int page = 1, Guid userId = default, CancellationToken cancellationToken = default)
    {
        if (!_isConfigured || _tmdbClient == null)
        {
            return GetNotConfiguredResult<DiscoveryTvShowDto>();
        }

        if (string.IsNullOrWhiteSpace(query))
        {
            _logger.LogWarning("SearchTvShowsAsync called with empty query");
            return new DiscoveryPagedResultDto<DiscoveryTvShowDto>();
        }

        _logger.LogInformation("Searching TV shows for query: {Query}, year: {Year}, page: {Page}", query, year, page);

        var cacheKey = $"search-tvshows-{query}-{year}-{page}-{_options.TmdbLanguage}";

        if (_cache.TryGetValue(cacheKey, out DiscoveryPagedResultDto<DiscoveryTvShowDto>? cached) && cached != null)
        {
            _logger.LogDebug("Returning cached TV show search results for query: {Query}", query);

            // Create a copy of the cached results to avoid mutating the cache
            var showsCopy = cached.Results.Select(s => new DiscoveryTvShowDto
            {
                Id = s.Id,
                Name = s.Name,
                OriginalName = s.OriginalName,
                Overview = s.Overview,
                PosterPath = s.PosterPath,
                BackdropPath = s.BackdropPath,
                FirstAirDate = s.FirstAirDate,
                FirstAirYear = s.FirstAirYear,
                VoteAverage = s.VoteAverage,
                VoteCount = s.VoteCount,
                Genres = s.Genres != null ? new List<string>(s.Genres) : new List<string>(),
                NumberOfSeasons = s.NumberOfSeasons,
                NumberOfEpisodes = s.NumberOfEpisodes,
                Status = s.Status,
                Seasons = s.Seasons != null ? new List<DiscoverySeasonDto>(s.Seasons) : new List<DiscoverySeasonDto>(),
                ExternalIds = s.ExternalIds,
                ExistsInLibrary = s.ExistsInLibrary,
                JellyfinItemId = s.JellyfinItemId,
                IsFavorite = false // Will be populated
            }).ToList();

            return new DiscoveryPagedResultDto<DiscoveryTvShowDto>
            {
                Page = cached.Page,
                TotalPages = cached.TotalPages,
                TotalResults = cached.TotalResults,
                Results = await PopulateTvShowFavoritesAsync(showsCopy, userId, cancellationToken).ConfigureAwait(false)
            };
        }

        try
        {
            // Use the overload without year filter if year is not specified (0 can cause issues)
            SearchContainer<SearchTv>? result;
            if (year.HasValue && year.Value > 0)
            {
                result = await _tmdbClient.SearchTvShowAsync(query, _options.TmdbLanguage, page, false, year.Value, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                result = await _tmdbClient.SearchTvShowAsync(query, _options.TmdbLanguage, page, false, 0, cancellationToken).ConfigureAwait(false);
            }

            _logger.LogInformation("TMDB returned {Count} TV shows for query: {Query}, total results: {Total}", result?.Results?.Count ?? 0, query, result?.TotalResults ?? 0);

            var shows = result?.Results?.Select(MapToTvShowDto).ToList() ?? new List<DiscoveryTvShowDto>();
            var dto = new DiscoveryPagedResultDto<DiscoveryTvShowDto>
            {
                Page = result?.Page ?? page,
                TotalPages = result?.TotalPages ?? 0,
                TotalResults = result?.TotalResults ?? 0,
                Results = await PopulateTvShowFavoritesAsync(shows, userId, cancellationToken).ConfigureAwait(false)
            };

            var cacheDto = new DiscoveryPagedResultDto<DiscoveryTvShowDto>
            {
                Page = dto.Page,
                TotalPages = dto.TotalPages,
                TotalResults = dto.TotalResults,
                Results = shows
            };
            _cache.Set(cacheKey, cacheDto, TimeSpan.FromMinutes(CacheDurationMinutes));
            return dto;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error searching TV shows on TMDB for query: {Query}", query);
            return new DiscoveryPagedResultDto<DiscoveryTvShowDto>();
        }
    }

    /// <inheritdoc />
    public async Task<DiscoveryTvShowDto?> GetTvShowDetailsAsync(int tmdbId, Guid userId = default, CancellationToken cancellationToken = default)
    {
        if (!_isConfigured || _tmdbClient == null)
        {
            _logger.LogWarning("GetTvShowDetailsAsync requested but TMDB API key is not configured");
            return null;
        }

        var cacheKey = $"tvshow-details-{tmdbId}-{_options.TmdbLanguage}";

        if (_cache.TryGetValue(cacheKey, out DiscoveryTvShowDto? cached) && cached != null)
        {
            // Create a copy of the cached result to avoid mutating the cache
            var showCopy = new DiscoveryTvShowDto
            {
                Id = cached.Id,
                Name = cached.Name,
                OriginalName = cached.OriginalName,
                Overview = cached.Overview,
                PosterPath = cached.PosterPath,
                BackdropPath = cached.BackdropPath,
                FirstAirDate = cached.FirstAirDate,
                FirstAirYear = cached.FirstAirYear,
                VoteAverage = cached.VoteAverage,
                VoteCount = cached.VoteCount,
                Genres = cached.Genres != null ? new List<string>(cached.Genres) : new List<string>(),
                NumberOfSeasons = cached.NumberOfSeasons,
                NumberOfEpisodes = cached.NumberOfEpisodes,
                Status = cached.Status,
                Seasons = cached.Seasons != null ? new List<DiscoverySeasonDto>(cached.Seasons) : new List<DiscoverySeasonDto>(),
                ExternalIds = cached.ExternalIds,
                ExistsInLibrary = cached.ExistsInLibrary,
                JellyfinItemId = cached.JellyfinItemId,
                IsFavorite = false // Will be populated
            };

            return await PopulateTvShowFavoriteAsync(showCopy, userId, cancellationToken).ConfigureAwait(false);
        }

        try
        {
            var show = await _tmdbClient.GetTvShowAsync(tmdbId, TvShowMethods.ExternalIds, _options.TmdbLanguage, null, cancellationToken).ConfigureAwait(false);

            if (show == null)
            {
                return null;
            }

            var dto = new DiscoveryTvShowDto
            {
                Id = show.Id,
                Name = show.Name ?? string.Empty,
                OriginalName = show.OriginalName ?? string.Empty,
                Overview = show.Overview ?? string.Empty,
                PosterPath = GetImageUrl(show.PosterPath),
                BackdropPath = GetImageUrl(show.BackdropPath, "w1280"),
                FirstAirDate = show.FirstAirDate,
                FirstAirYear = show.FirstAirDate?.Year,
                VoteAverage = show.VoteAverage,
                VoteCount = show.VoteCount,
                Genres = show.Genres?.Select(g => g.Name ?? string.Empty).ToList() ?? new List<string>(),
                NumberOfSeasons = show.NumberOfSeasons,
                NumberOfEpisodes = show.NumberOfEpisodes,
                Status = show.Status,
                Seasons = show.Seasons?.Select(s => new DiscoverySeasonDto
                {
                    Id = s.Id,
                    SeasonNumber = s.SeasonNumber,
                    Name = s.Name ?? $"Season {s.SeasonNumber}",
                    Overview = s.Overview ?? string.Empty,
                    PosterPath = GetImageUrl(s.PosterPath),
                    AirDate = s.AirDate,
                    EpisodeCount = s.EpisodeCount
                }).ToList() ?? new List<DiscoverySeasonDto>(),
                ExternalIds = show.ExternalIds != null ? new DiscoveryExternalIdsDto
                {
                    ImdbId = show.ExternalIds.ImdbId,
                    TvdbId = int.TryParse(show.ExternalIds.TvdbId, out var tvdbId) ? tvdbId : null
                } : null
            };

            _cache.Set(cacheKey, dto, TimeSpan.FromMinutes(CacheDurationMinutes));
            return await PopulateTvShowFavoriteAsync(dto, userId, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error fetching TV show details from TMDB for ID {TmdbId}", tmdbId);
            return null;
        }
    }

    /// <inheritdoc />
    public async Task<DiscoverySeasonDto?> GetSeasonDetailsAsync(int tmdbId, int seasonNumber, CancellationToken cancellationToken = default)
    {
        if (!_isConfigured || _tmdbClient == null)
        {
            _logger.LogWarning("GetSeasonDetailsAsync requested but TMDB API key is not configured");
            return null;
        }

        var cacheKey = $"season-details-{tmdbId}-{seasonNumber}-{_options.TmdbLanguage}";

        if (_cache.TryGetValue(cacheKey, out DiscoverySeasonDto? cached))
        {
            return cached;
        }

        try
        {
            var season = await _tmdbClient.GetTvSeasonAsync(tmdbId, seasonNumber, TvSeasonMethods.Undefined, _options.TmdbLanguage, null, cancellationToken).ConfigureAwait(false);

            if (season == null)
            {
                return null;
            }

            var dto = new DiscoverySeasonDto
            {
                Id = season.Id ?? 0,
                SeasonNumber = season.SeasonNumber,
                Name = season.Name ?? $"Season {season.SeasonNumber}",
                Overview = season.Overview ?? string.Empty,
                PosterPath = GetImageUrl(season.PosterPath),
                AirDate = season.AirDate,
                EpisodeCount = season.Episodes?.Count ?? 0,
                Episodes = season.Episodes?.Select(e => new DiscoveryEpisodeDto
                {
                    Id = e.Id,
                    EpisodeNumber = (int)e.EpisodeNumber,
                    SeasonNumber = e.SeasonNumber,
                    Name = e.Name ?? $"Episode {e.EpisodeNumber}",
                    Overview = e.Overview ?? string.Empty,
                    StillPath = GetImageUrl(e.StillPath),
                    AirDate = e.AirDate,
                    VoteAverage = e.VoteAverage,
                    Runtime = e.Runtime
                }).ToList() ?? new List<DiscoveryEpisodeDto>()
            };

            _cache.Set(cacheKey, dto, TimeSpan.FromMinutes(CacheDurationMinutes));
            return dto;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error fetching season details from TMDB for show {TmdbId} season {SeasonNumber}", tmdbId, seasonNumber);
            return null;
        }
    }

    /// <inheritdoc />
    public async Task<DiscoveryEpisodeDto?> GetEpisodeDetailsAsync(int tmdbId, int seasonNumber, int episodeNumber, CancellationToken cancellationToken = default)
    {
        if (!_isConfigured || _tmdbClient == null)
        {
            _logger.LogWarning("GetEpisodeDetailsAsync requested but TMDB API key is not configured");
            return null;
        }

        var cacheKey = $"episode-details-{tmdbId}-{seasonNumber}-{episodeNumber}-{_options.TmdbLanguage}";

        if (_cache.TryGetValue(cacheKey, out DiscoveryEpisodeDto? cached))
        {
            return cached;
        }

        try
        {
            var episode = await _tmdbClient.GetTvEpisodeAsync(tmdbId, seasonNumber, episodeNumber, TvEpisodeMethods.Undefined, _options.TmdbLanguage, null, cancellationToken).ConfigureAwait(false);

            if (episode == null)
            {
                return null;
            }

            var dto = new DiscoveryEpisodeDto
            {
                Id = episode.Id ?? 0,
                EpisodeNumber = (int)episode.EpisodeNumber,
                SeasonNumber = episode.SeasonNumber,
                Name = episode.Name ?? $"Episode {episode.EpisodeNumber}",
                Overview = episode.Overview ?? string.Empty,
                StillPath = GetImageUrl(episode.StillPath),
                AirDate = episode.AirDate,
                VoteAverage = episode.VoteAverage,
                Runtime = episode.Runtime
            };

            _cache.Set(cacheKey, dto, TimeSpan.FromMinutes(CacheDurationMinutes));
            return dto;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error fetching episode details from TMDB for show {TmdbId} S{SeasonNumber}E{EpisodeNumber}", tmdbId, seasonNumber, episodeNumber);
            return null;
        }
    }

    /// <inheritdoc />
    public string? GetImageUrl(string? path, string size = "w500")
    {
        if (string.IsNullOrEmpty(path))
        {
            return null;
        }

        return $"{TmdbImageBaseUrl}{size}{path}";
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
            _tmdbClient?.Dispose();
        }

        _disposed = true;
    }

    private async Task<List<DiscoveryMovieDto>> PopulateMovieFavoritesAsync(List<DiscoveryMovieDto> movies, Guid userId, CancellationToken cancellationToken)
    {
        if (userId == Guid.Empty || movies.Count == 0)
        {
            return movies;
        }

        try
        {
            var tmdbIds = movies.Select(m => m.Id).ToList();
            var favorites = await _favoriteRepository.GetFavoriteStatusAsync(userId, tmdbIds, "movie", cancellationToken).ConfigureAwait(false);

            foreach (var movie in movies)
            {
                movie.IsFavorite = favorites.TryGetValue(movie.Id, out var isFav) && isFav;
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to populate movie favorites for user {UserId}", userId);
        }

        return movies;
    }

    private async Task<List<DiscoveryTvShowDto>> PopulateTvShowFavoritesAsync(List<DiscoveryTvShowDto> shows, Guid userId, CancellationToken cancellationToken)
    {
        if (userId == Guid.Empty || shows.Count == 0)
        {
            return shows;
        }

        try
        {
            var tmdbIds = shows.Select(s => s.Id).ToList();
            var favorites = await _favoriteRepository.GetFavoriteStatusAsync(userId, tmdbIds, "tvshow", cancellationToken).ConfigureAwait(false);

            foreach (var show in shows)
            {
                show.IsFavorite = favorites.TryGetValue(show.Id, out var isFav) && isFav;
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to populate TV show favorites for user {UserId}", userId);
        }

        return shows;
    }

    private async Task<DiscoveryMovieDto?> PopulateMovieFavoriteAsync(DiscoveryMovieDto? movie, Guid userId, CancellationToken cancellationToken)
    {
        if (movie == null || userId == Guid.Empty)
        {
            return movie;
        }

        try
        {
            movie.IsFavorite = await _favoriteRepository.IsFavoritedAsync(userId, movie.Id, "movie", cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to populate movie favorite for user {UserId}", userId);
        }

        return movie;
    }

    private async Task<DiscoveryTvShowDto?> PopulateTvShowFavoriteAsync(DiscoveryTvShowDto? show, Guid userId, CancellationToken cancellationToken)
    {
        if (show == null || userId == Guid.Empty)
        {
            return show;
        }

        try
        {
            show.IsFavorite = await _favoriteRepository.IsFavoritedAsync(userId, show.Id, "tvshow", cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to populate TV show favorite for user {UserId}", userId);
        }

        return show;
    }

    private DiscoveryMovieDto MapToMovieDto(SearchMovie movie)
    {
        return new DiscoveryMovieDto
        {
            Id = movie.Id,
            Title = movie.Title ?? string.Empty,
            OriginalTitle = movie.OriginalTitle ?? string.Empty,
            Overview = movie.Overview ?? string.Empty,
            PosterPath = GetImageUrl(movie.PosterPath),
            BackdropPath = GetImageUrl(movie.BackdropPath, "w1280"),
            ReleaseDate = movie.ReleaseDate,
            ReleaseYear = movie.ReleaseDate?.Year,
            VoteAverage = movie.VoteAverage,
            VoteCount = movie.VoteCount
        };
    }

    private DiscoveryTvShowDto MapToTvShowDto(SearchTv show)
    {
        return new DiscoveryTvShowDto
        {
            Id = show.Id,
            Name = show.Name ?? string.Empty,
            OriginalName = show.OriginalName ?? string.Empty,
            Overview = show.Overview ?? string.Empty,
            PosterPath = GetImageUrl(show.PosterPath),
            BackdropPath = GetImageUrl(show.BackdropPath, "w1280"),
            FirstAirDate = show.FirstAirDate,
            FirstAirYear = show.FirstAirDate?.Year,
            VoteAverage = show.VoteAverage,
            VoteCount = show.VoteCount
        };
    }
}
