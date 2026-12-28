using System.Collections.Concurrent;
using System.Globalization;
using Jellyfin.Plugin.Filmweb.Configuration;
using Jellyfin.Plugin.Filmweb.Model;
using Jellyfin.Plugin.Filmweb.Providers;
using Jellyfin.Plugin.Filmweb.Storage;
using Jellyfin.Data.Enums;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Filmweb.Ratings;

/// <summary>
/// Filmweb ratings of single episodes, looked up when an episode page or the player asks for one and then cached.
/// The episode is matched by season and episode number within the series' Filmweb entry.
/// </summary>
public sealed class EpisodeRatingsService
{
    private const string PathKey = "filmweb_path";
    private static readonly TimeSpan SeasonListTtl = TimeSpan.FromHours(1);

    private readonly FilmwebClient _filmweb;
    private readonly RatingsCache _seriesCache;
    private readonly ILibraryManager _libraryManager;
    private readonly JsonFileStore<EpisodeRating> _store;
    private readonly ConcurrentDictionary<string, (DateTimeOffset Fetched, IReadOnlyList<FilmwebClient.FilmwebEpisode> Episodes)> _seasons = new();
    private readonly SemaphoreSlim _lookupLock = new(1, 1);

    public EpisodeRatingsService(FilmwebClient filmweb, RatingsCache seriesCache, ILibraryManager libraryManager, ILogger<EpisodeRatingsService> logger)
    {
        _filmweb = filmweb;
        _libraryManager = libraryManager;
        _seriesCache = seriesCache;
        var folder = Path.Combine(Plugin.Instance?.CacheFolderPath ?? Path.GetTempPath(), "episodes");
        _store = new JsonFileStore<EpisodeRating>(folder, logger);
    }

    private static PluginConfiguration Config => Plugin.Instance?.Configuration ?? new PluginConfiguration();

    /// <summary>Gets the episodes of one series in the library (no virtual placeholders for missing episodes).</summary>
    public IReadOnlyList<Episode> GetEpisodes(BaseItem series) =>
        _libraryManager.GetItemList(new InternalItemsQuery
        {
            IncludeItemTypes = [BaseItemKind.Episode],
            AncestorIds = [series.Id],
            IsVirtualItem = false,
            Recursive = true,
        }).OfType<Episode>().ToList();

    /// <summary>Gets a value indicating whether asking for the episode would query Filmweb now (no fresh cache entry).</summary>
    public bool NeedsLookup(Episode episode, TitleRatings series) =>
        TryGetNumbers(episode, out _, out _) && TryGetSeriesId(series, out var text, out _) && !IsFresh(_store.Get(episode.Id.ToString("N")), text);

    /// <summary>Gets the cached rating of an episode without asking Filmweb.</summary>
    public EpisodeRating? GetCached(Guid episodeId) => _store.Get(episodeId.ToString("N"));

    /// <summary>
    /// Writes the episode's Filmweb rating into its community rating when series use the Filmweb users' rating there.
    /// Returns true when the value changed (the caller saves the item).
    /// </summary>
    public static bool ApplyToEpisode(Episode episode, EpisodeRating? rating, PluginConfiguration cfg)
    {
        if (!WritesEpisodes(cfg) || rating?.Value is not { } value || !(cfg.OverwriteExistingRatings || episode.CommunityRating is null or 0))
        {
            return false;
        }

        var rounded = (float)Math.Round(value, 1, MidpointRounding.AwayFromZero);
        if (episode.CommunityRating is { } current && Math.Abs(current - rounded) <= 0.001f)
        {
            return false;
        }

        episode.CommunityRating = rounded;
        return true;
    }

    /// <summary>Gets "filmweb" when the episode's star value is its Filmweb rating (so the page shows the Filmweb logo), else null.</summary>
    public static string? AppliedSource(Episode episode, EpisodeRating rating, PluginConfiguration cfg) =>
        WritesEpisodes(cfg) && rating.Value is { } v && episode.CommunityRating is { } c && Math.Abs(c - v) < 0.051f ? RatingSources.Filmweb : null;

    /// <summary>Episodes follow the series setting; only the users' rating exists per episode on Filmweb.</summary>
    private static bool WritesEpisodes(PluginConfiguration cfg) =>
        cfg.EpisodeRatings && RatingSources.Normalize(cfg.SeriesCommunitySource) == RatingSources.Filmweb;

    public Task SaveAsync(Episode episode, CancellationToken cancellationToken) =>
        _libraryManager.UpdateItemAsync(episode, episode.GetParent(), ItemUpdateType.MetadataEdit, cancellationToken);

    private static bool TryGetNumbers(Episode episode, out int season, out int number)
    {
        season = episode.ParentIndexNumber ?? 0;
        number = episode.IndexNumber ?? 0;
        return season > 0 && number > 0;
    }

    private static bool TryGetSeriesId(TitleRatings series, out string text, out int id)
    {
        id = 0;
        return series.Ids.TryGetValue("filmweb", out text!) && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out id) && id > 0;
    }

    /// <summary>
    /// Gets the episode's Filmweb rating, from the cache when fresh, otherwise from Filmweb. Null when the episode has no
    /// season / episode number (or is a special) or the series has no Filmweb id.
    /// </summary>
    public async Task<EpisodeRating?> GetAsync(Episode episode, TitleRatings series, CancellationToken cancellationToken)
    {
        if (!TryGetNumbers(episode, out var season, out var number) || !TryGetSeriesId(series, out var seriesIdText, out var seriesId))
        {
            return null;
        }

        var key = episode.Id.ToString("N");
        var cached = _store.Get(key);
        if (IsFresh(cached, seriesIdText))
        {
            return cached;
        }

        // one lookup at a time, so the episode page and the player asking together do not query Filmweb twice
        await _lookupLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            cached = _store.Get(key);
            return IsFresh(cached, seriesIdText) ? cached : await LookupAsync(episode, series, seriesId, seriesIdText, season, number, key, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _lookupLock.Release();
        }
    }

    private static bool IsFresh([System.Diagnostics.CodeAnalysis.NotNullWhen(true)] EpisodeRating? entry, string seriesIdText) =>
        entry is not null && entry.FilmwebSeriesId == seriesIdText && entry.FetchedUtc + Ttl(entry) > DateTimeOffset.UtcNow;

    private async Task<EpisodeRating> LookupAsync(Episode episode, TitleRatings series, int seriesId, string seriesIdText, int season, int number, string key, CancellationToken cancellationToken)
    {
        var result = new EpisodeRating { ItemId = episode.Id, FilmwebSeriesId = seriesIdText, FetchedUtc = DateTimeOffset.UtcNow };
        var episodes = await GetSeasonAsync(seriesId, season, cancellationToken).ConfigureAwait(false);
        var match = episodes?.FirstOrDefault(e => e.EpisodeNumber == number);
        if (episodes is null)
        {
            result.Failed = true;
        }
        else if (match is not null)
        {
            result.FilmwebEpisodeId = match.Id;
            var rating = await _filmweb.GetEpisodeRatingAsync(match.Id, cancellationToken).ConfigureAwait(false);
            result.Value = rating is null ? null : Math.Round(rating.Rating, 1);
            result.Votes = rating?.Votes;
            var path = await GetSeriesPathAsync(seriesId, series, cancellationToken).ConfigureAwait(false);
            result.Url = path is null
                ? FilmwebClient.UrlFor(seriesId)
                : "https://www.filmweb.pl" + path + "/episode/" + season.ToString(CultureInfo.InvariantCulture) + "/" + number.ToString(CultureInfo.InvariantCulture);
        }

        await _store.SetAsync(key, result, cancellationToken).ConfigureAwait(false);
        return result;
    }

    /// <summary>Failures are retried after 12 hours, unrated or unknown episodes after a week at most (new episodes get rated).</summary>
    private static TimeSpan Ttl(EpisodeRating entry)
    {
        var full = TimeSpan.FromDays(Math.Max(1, Config.CacheDays));
        if (entry.Failed)
        {
            return TimeSpan.FromHours(12);
        }

        return entry.Value is null && full > TimeSpan.FromDays(7) ? TimeSpan.FromDays(7) : full;
    }

    private async Task<IReadOnlyList<FilmwebClient.FilmwebEpisode>?> GetSeasonAsync(int seriesId, int season, CancellationToken cancellationToken)
    {
        var key = seriesId.ToString(CultureInfo.InvariantCulture) + "/" + season.ToString(CultureInfo.InvariantCulture);
        if (_seasons.TryGetValue(key, out var hit) && hit.Fetched + SeasonListTtl > DateTimeOffset.UtcNow)
        {
            return hit.Episodes;
        }

        var episodes = await _filmweb.GetSeasonEpisodesAsync(seriesId, season, cancellationToken).ConfigureAwait(false);
        if (episodes is not null)
        {
            _seasons[key] = (DateTimeOffset.UtcNow, episodes);
        }

        return episodes;
    }

    /// <summary>The series page path, resolved once and kept with the series' cache entry.</summary>
    private async Task<string?> GetSeriesPathAsync(int seriesId, TitleRatings series, CancellationToken cancellationToken)
    {
        var suffix = "-" + seriesId.ToString(CultureInfo.InvariantCulture);
        if (series.Ids.TryGetValue(PathKey, out var known) && known.EndsWith(suffix, StringComparison.Ordinal))
        {
            return known;
        }

        var path = await _filmweb.ResolveTitlePathAsync(seriesId, cancellationToken).ConfigureAwait(false);
        if (path is not null)
        {
            series.Ids[PathKey] = path;
            await _seriesCache.SetAsync(series, cancellationToken).ConfigureAwait(false);
        }

        return path;
    }
}
