using Jellyfin.Plugin.Filmweb.Model;
using Jellyfin.Plugin.Filmweb.Ratings;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Model.Tasks;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Filmweb.Tasks;

/// <summary>
/// Scheduled task: walks the library and refreshes ratings whose cache entry is stale.
/// </summary>
public sealed class RefreshRatingsTask : IScheduledTask, IConfigurableScheduledTask
{
    private readonly RatingsService _ratings;
    private readonly EpisodeRatingsService _episodes;
    private readonly ILogger<RefreshRatingsTask> _logger;

    public RefreshRatingsTask(RatingsService ratings, EpisodeRatingsService episodes, ILogger<RefreshRatingsTask> logger)
    {
        _episodes = episodes;
        _ratings = ratings;
        _logger = logger;
    }

    public string Name => "Refresh Filmweb ratings";

    public string Key => "FilmwebRefreshRatings";

    public string Description => "Fetches Filmweb ratings for movies, series and episodes and updates their community/critic ratings.";

    public string Category => "Filmweb";

    public bool IsHidden => false;

    public bool IsEnabled => true;

    public bool IsLogged => true;

    public IEnumerable<TaskTriggerInfo> GetDefaultTriggers()
    {
        yield return new TaskTriggerInfo
        {
            Type = TaskTriggerInfoType.IntervalTrigger,
            IntervalTicks = TimeSpan.FromHours(24).Ticks,
        };
    }

    public async Task ExecuteAsync(IProgress<double> progress, CancellationToken cancellationToken)
    {
        var cfg = Plugin.Instance?.Configuration ?? new Configuration.PluginConfiguration();
        var items = _ratings.GetLibraryItems();
        var max = cfg.MaxItemsPerRun;
        var counts = new Dictionary<RefreshOutcome, int>();
        var fetched = 0;
        var titlesShare = cfg.EpisodeRatings ? 50.0 : 100.0;
        _logger.LogInformation("Filmweb: refreshing ratings for {Count} items", items.Count);

        for (var i = 0; i < items.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var item = items[i];
            RefreshOutcome outcome;
            try
            {
                outcome = await _ratings.RefreshAsync(item, force: false, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Filmweb: refresh failed for {Name}", item.Name);
                outcome = RefreshOutcome.Skipped;
            }

            counts[outcome] = counts.GetValueOrDefault(outcome) + 1;
            if (outcome is not RefreshOutcome.FreshInCache and not RefreshOutcome.Skipped)
            {
                fetched++;
                if (max > 0 && fetched >= max)
                {
                    _logger.LogInformation("Filmweb: reached MaxItemsPerRun ({Max}); the rest will be picked up next run.", max);
                    _logger.LogInformation("Filmweb: refresh finished. {Summary}", string.Join(", ", counts.Select(kv => $"{kv.Key}={kv.Value}")));
                    progress.Report(100);
                    return;
                }
            }

            progress.Report(titlesShare * (i + 1) / items.Count);
        }

        _logger.LogInformation("Filmweb: refresh finished. {Summary}", string.Join(", ", counts.Select(kv => $"{kv.Key}={kv.Value}")));
        if (cfg.EpisodeRatings)
        {
            await RefreshEpisodesAsync(items, cfg, max, fetched, progress, titlesShare, cancellationToken).ConfigureAwait(false);
        }

        progress.Report(100);
    }

    /// <summary>
    /// Episodes of the covered series that Filmweb knows: fetches the stale ones and writes every known rating into the
    /// episode (again each run, so a metadata refresh that put another provider's value back gets corrected).
    /// </summary>
    private async Task RefreshEpisodesAsync(IReadOnlyList<BaseItem> items, Configuration.PluginConfiguration cfg, int max, int fetched, IProgress<double> progress, double offset, CancellationToken cancellationToken)
    {
        var work = new List<(Episode Episode, TitleRatings Series)>();
        foreach (var series in items.OfType<Series>())
        {
            var cached = _ratings.GetCached(series.Id);
            if (cached is not null && cached.Ids.ContainsKey("filmweb"))
            {
                work.AddRange(_episodes.GetEpisodes(series).Select(e => (e, cached)));
            }
        }

        _logger.LogInformation("Filmweb: refreshing ratings for {Count} episodes", work.Count);
        int looked = 0, rated = 0, written = 0;
        for (var i = 0; i < work.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var (episode, series) = work[i];
            try
            {
                var needsLookup = _episodes.NeedsLookup(episode, series);
                if (needsLookup && max > 0 && fetched >= max)
                {
                    _logger.LogInformation("Filmweb: reached MaxItemsPerRun ({Max}); the remaining episodes will be picked up next run.", max);
                    break;
                }

                var rating = needsLookup
                    ? await _episodes.GetAsync(episode, series, cancellationToken).ConfigureAwait(false)
                    : _episodes.GetCached(episode.Id);
                if (needsLookup)
                {
                    fetched++;
                    looked++;
                }

                if (rating?.Value is not null)
                {
                    rated++;
                }

                if (EpisodeRatingsService.ApplyToEpisode(episode, rating, cfg))
                {
                    await _episodes.SaveAsync(episode, cancellationToken).ConfigureAwait(false);
                    written++;
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Filmweb: episode refresh failed for {Name}", episode.Name);
            }

            progress.Report(offset + ((100.0 - offset) * (i + 1) / work.Count));
        }

        _logger.LogInformation("Filmweb: episodes finished. looked up={Looked}, with a rating={Rated}, written={Written}", looked, rated, written);
    }
}
