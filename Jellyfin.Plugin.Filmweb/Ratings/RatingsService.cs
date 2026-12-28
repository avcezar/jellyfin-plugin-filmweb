using System.Globalization;
using Jellyfin.Data.Enums;
using Jellyfin.Plugin.Filmweb.Configuration;
using Jellyfin.Plugin.Filmweb.Model;
using Jellyfin.Plugin.Filmweb.Providers;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Entities;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Filmweb.Ratings;

public enum RefreshOutcome
{
    Updated,
    Unchanged,
    FreshInCache,
    NotFound,
    Failed,
    Skipped,
}

/// <summary>
/// Fetches the Filmweb ratings of one item, caches them and writes the chosen ones into Jellyfin's
/// CommunityRating / CriticRating fields.
/// </summary>
public sealed class RatingsService
{
    private readonly ILibraryManager _libraryManager;
    private readonly FilmwebClient _filmweb;
    private readonly RatingsCache _cache;
    private readonly ILogger<RatingsService> _logger;
    private readonly HashSet<Guid> _providerIdTouched = [];

    public RatingsService(ILibraryManager libraryManager, FilmwebClient filmweb, RatingsCache cache, ILogger<RatingsService> logger)
    {
        _libraryManager = libraryManager;
        _filmweb = filmweb;
        _cache = cache;
        _logger = logger;
    }

    private static PluginConfiguration Config => Plugin.Instance?.Configuration ?? new PluginConfiguration();

    public static bool IsSupported(BaseItem item) => item is Movie or Series;

    /// <summary>Gets a value indicating whether a rating source may be shown or written (critics can be switched off).</summary>
    public static bool IsShown(string? source, PluginConfiguration? cfg = null) =>
        (cfg ?? Config).ShowCriticsRating || !string.Equals(source, RatingSources.FilmwebCritics, StringComparison.OrdinalIgnoreCase);

    /// <summary>Gets the library ids picked in the settings, or null when every library is covered.</summary>
    private static HashSet<Guid>? SelectedLibraryIds(PluginConfiguration cfg)
    {
        if (cfg.AllLibraries)
        {
            return null;
        }

        return (cfg.SelectedLibraries ?? []).Select(s => Guid.TryParse(s, out var g) ? g : Guid.Empty).Where(g => g != Guid.Empty).ToHashSet();
    }

    /// <summary>
    /// Gets a value indicating whether the item lies in a library the plugin covers (an item can sit in several libraries;
    /// one picked library is enough).
    /// </summary>
    public bool IsInSelectedLibraries(BaseItem item)
    {
        var selected = SelectedLibraryIds(Config);
        return selected is null || (selected.Count > 0 && _libraryManager.GetCollectionFolders(item).Any(f => selected.Contains(f.Id)));
    }

    public TitleRatings? GetCached(Guid itemId) => _cache.Get(itemId);

    /// <summary>
    /// Gets every supported item of the covered libraries (movies and series, no virtual placeholders).
    /// </summary>
    public IReadOnlyList<BaseItem> GetLibraryItems()
    {
        var selected = SelectedLibraryIds(Config);
        if (selected is { Count: 0 })
        {
            return [];
        }

        var query = new InternalItemsQuery
        {
            IncludeItemTypes = [BaseItemKind.Movie, BaseItemKind.Series],
            IsVirtualItem = false,
            Recursive = true,
        };
        if (selected is not null)
        {
            query.AncestorIds = selected.ToArray();
        }

        return _libraryManager.GetItemList(query);
    }

    public async Task<RefreshOutcome> RefreshAsync(BaseItem item, bool force, CancellationToken cancellationToken)
    {
        if (!IsSupported(item) || !IsInSelectedLibraries(item))
        {
            return RefreshOutcome.Skipped;
        }

        var cfg = Config;
        var existing = _cache.Get(item.Id);
        var ttl = existing is not null && existing.FailedSources.Count > 0 ? TimeSpan.FromHours(12) : TimeSpan.FromDays(Math.Max(1, cfg.CacheDays));
        if (!force && existing is not null && existing.FetchedUtc + ttl > DateTimeOffset.UtcNow)
        {
            // Data is fresh; still make sure the Jellyfin fields reflect current settings.
            if (ApplyToItem(item, existing, cfg))
            {
                await SaveItemAsync(item, cancellationToken).ConfigureAwait(false);
                return RefreshOutcome.Updated;
            }

            return RefreshOutcome.FreshInCache;
        }

        var isSeries = item is Series;
        var result = existing ?? new TitleRatings { ItemId = item.Id };
        result.Kind = isSeries ? "show" : "movie";
        result.FailedSources.Clear();

        await RefreshFilmwebAsync(item, result, isSeries, cancellationToken).ConfigureAwait(false);

        result.FetchedUtc = DateTimeOffset.UtcNow;
        await _cache.SetAsync(result, cancellationToken).ConfigureAwait(false);

        if (ApplyToItem(item, result, cfg))
        {
            await SaveItemAsync(item, cancellationToken).ConfigureAwait(false);
            return RefreshOutcome.Updated;
        }

        if (result.FailedSources.Count > 0)
        {
            return RefreshOutcome.Failed;
        }

        return result.Ratings.Count == 0 ? RefreshOutcome.NotFound : RefreshOutcome.Unchanged;
    }

    private async Task RefreshFilmwebAsync(BaseItem item, TitleRatings result, bool isSeries, CancellationToken cancellationToken)
    {
        // An id typed into the metadata editor wins over the cached one, so corrections take effect on the next refresh.
        int filmwebId = 0;
        if (item.TryGetProviderId(FilmwebExternalId.ProviderKey, out var fromItem) && int.TryParse(fromItem, out var parsed))
        {
            filmwebId = parsed;
        }
        else if (result.Ids.TryGetValue("filmweb", out var fromCache) && int.TryParse(fromCache, out var parsedCache))
        {
            filmwebId = parsedCache;
        }
        else
        {
            var match = await _filmweb.FindAsync(isSeries, item.Name, item.OriginalTitle, item.ProductionYear, cancellationToken).ConfigureAwait(false);
            if (match is not null)
            {
                filmwebId = match.Id;
                item.SetProviderId(FilmwebExternalId.ProviderKey, match.Id.ToString(CultureInfo.InvariantCulture));
                _providerIdTouched.Add(item.Id);
            }
        }

        if (filmwebId <= 0)
        {
            result.Ratings.Clear();
            result.Ids.Remove("filmweb");
            return;
        }

        result.Ids["filmweb"] = filmwebId.ToString(CultureInfo.InvariantCulture);
        var ratings = await _filmweb.GetRatingsAsync(filmwebId, cancellationToken).ConfigureAwait(false);
        if (ratings is null)
        {
            result.FailedSources.Add(RatingSources.Filmweb);
            _logger.LogDebug("Filmweb: no ratings returned for {Name} (id {Id})", item.Name, filmwebId);
            return;
        }

        var url = FilmwebClient.UrlFor(filmwebId);
        result.Ratings.Clear();
        if (ratings.UserRating.HasValue)
        {
            result.Upsert(new RatingEntry
            {
                Source = RatingSources.Filmweb,
                Value = Math.Round(ratings.UserRating.Value, 1),
                Score = RatingSources.ToScore(RatingSources.Filmweb, ratings.UserRating),
                Votes = ratings.UserVotes,
                Url = url,
            });
        }

        if (ratings.CriticRating.HasValue)
        {
            result.Upsert(new RatingEntry
            {
                Source = RatingSources.FilmwebCritics,
                Value = Math.Round(ratings.CriticRating.Value, 1),
                Score = RatingSources.ToScore(RatingSources.FilmwebCritics, ratings.CriticRating),
                Votes = ratings.CriticVotes,
                Url = url,
            });
        }
    }

    /// <summary>
    /// Writes the configured sources into the item's rating fields. Returns true when anything changed.
    /// </summary>
    public bool ApplyToItem(BaseItem item, TitleRatings ratings, PluginConfiguration cfg)
    {
        var isSeries = item is Series;
        var changed = _providerIdTouched.Remove(item.Id);

        var community = Pick(ratings, cfg, isSeries ? cfg.SeriesCommunitySource : cfg.MovieCommunitySource, out var communitySource);
        if (community is not null && (cfg.OverwriteExistingRatings || item.CommunityRating is null or 0))
        {
            var value = community.ValueOutOf10;
            if (value.HasValue && (item.CommunityRating is null || Math.Abs(item.CommunityRating.Value - value.Value) > 0.001f))
            {
                item.CommunityRating = value;
                changed = true;
            }
        }

        var critic = Pick(ratings, cfg, isSeries ? cfg.SeriesCriticSource : cfg.MovieCriticSource, out var criticSource);
        if (critic is not null && (cfg.OverwriteExistingRatings || item.CriticRating is null or 0))
        {
            var value = critic.Score;
            if (value.HasValue && (item.CriticRating is null || Math.Abs(item.CriticRating.Value - value.Value) > 0.001f))
            {
                item.CriticRating = value;
                changed = true;
            }
        }

        ratings.AppliedCommunitySource = communitySource;
        ratings.AppliedCriticSource = criticSource;
        return changed;
    }

    /// <summary>
    /// Which Filmweb rating the item's star and critic values come from, judged from the current settings and the
    /// values Jellyfin holds now (so a value another provider wrote gets no Filmweb logo).
    /// </summary>
    public static (string? Community, string? Critic) AppliedSources(BaseItem item, TitleRatings ratings, PluginConfiguration cfg)
    {
        var isSeries = item is Series;
        var community = Pick(ratings, cfg, isSeries ? cfg.SeriesCommunitySource : cfg.MovieCommunitySource, out var communitySource);
        var critic = Pick(ratings, cfg, isSeries ? cfg.SeriesCriticSource : cfg.MovieCriticSource, out var criticSource);
        var communityShown = community?.ValueOutOf10 is { } c && item.CommunityRating is { } ic && Math.Abs(ic - c) < 0.051f;
        var criticShown = critic?.Score is { } s && item.CriticRating is { } icr && Math.Abs(icr - s) < 0.51f;
        return (communityShown ? communitySource : null, criticShown ? criticSource : null);
    }

    private static RatingEntry? Pick(TitleRatings ratings, PluginConfiguration cfg, string? source, out string? used)
    {
        var key = RatingSources.Normalize(source);
        var entry = key.Length > 0 && key != "none" && IsShown(key, cfg) ? ratings.Find(key) : null;
        used = entry is null ? null : key;
        return entry;
    }

    private async Task SaveItemAsync(BaseItem item, CancellationToken cancellationToken)
    {
        await _libraryManager.UpdateItemAsync(item, item.GetParent(), ItemUpdateType.MetadataEdit, cancellationToken).ConfigureAwait(false);
    }
}
