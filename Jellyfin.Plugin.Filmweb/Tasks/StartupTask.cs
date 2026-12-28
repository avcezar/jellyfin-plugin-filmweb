using Jellyfin.Plugin.Filmweb.Ratings;
using Jellyfin.Plugin.Filmweb.Sections;
using MediaBrowser.Model.Tasks;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Filmweb.Tasks;

/// <summary>
/// Runs at server startup (after every plugin is loaded): registers home screen sections and, when the library holds
/// movies or series the plugin has never looked up (right after installation, or titles added since), queues the
/// ratings refresh at once instead of waiting for its daily trigger.
/// A startup-triggered task is used because plugin constructors run before other plugins exist.
/// </summary>
public sealed class StartupTask : IScheduledTask, IConfigurableScheduledTask
{
    private readonly ILogger<StartupTask> _logger;
    private readonly ITaskManager _taskManager;
    private readonly RatingsService _ratings;
    private readonly EpisodeRatingsService _episodes;

    public StartupTask(ILogger<StartupTask> logger, ITaskManager taskManager, RatingsService ratings, EpisodeRatingsService episodes)
    {
        _episodes = episodes;
        _logger = logger;
        _taskManager = taskManager;
        _ratings = ratings;
    }

    public static int RegisteredSections { get; private set; }

    public string Name => "Filmweb startup";

    public string Key => "FilmwebStartup";

    public string Description => "Registers Filmweb home screen sections and starts the ratings refresh when titles have never been looked up.";

    public string Category => "Filmweb";

    public bool IsHidden => true;

    public bool IsEnabled => true;

    public bool IsLogged => false;

    public IEnumerable<TaskTriggerInfo> GetDefaultTriggers()
    {
        yield return new TaskTriggerInfo { Type = TaskTriggerInfoType.StartupTrigger };
    }

    public Task ExecuteAsync(IProgress<double> progress, CancellationToken cancellationToken)
    {
        if (Plugin.Instance?.Configuration.EnableHomeSections == true)
        {
            RegisteredSections = HomeSectionsBridge.RegisterAll(SectionCatalog.ConfiguredKeys(), _logger);
        }

        // Every looked-up title gets a cache entry, found on Filmweb or not, so a missing entry means "never checked".
        var items = _ratings.GetLibraryItems();
        var neverChecked = items.Count(item => _ratings.GetCached(item.Id) is null);
        var episodesPending = Plugin.Instance?.Configuration.EpisodeRatings == true && items.OfType<MediaBrowser.Controller.Entities.TV.Series>().Any(series =>
            _ratings.GetCached(series.Id) is { } cached && cached.Ids.ContainsKey("filmweb") && _episodes.GetEpisodes(series).Any(e => _episodes.NeedsLookup(e, cached)));
        if (neverChecked > 0 || episodesPending)
        {
            _logger.LogInformation("Filmweb: {Count} titles have no Filmweb lookup yet (episodes waiting: {Episodes}); starting the ratings refresh now.", neverChecked, episodesPending);
            _taskManager.QueueScheduledTask<RefreshRatingsTask>();
        }

        progress.Report(100);
        return Task.CompletedTask;
    }
}
