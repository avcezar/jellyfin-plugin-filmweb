using Jellyfin.Plugin.Filmweb.Sections;
using MediaBrowser.Model.Tasks;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Filmweb.Tasks;

/// <summary>
/// Runs at server startup (after every plugin is loaded) to register home screen sections.
/// A startup-triggered task is used because plugin constructors run before other plugins exist.
/// </summary>
public sealed class StartupTask : IScheduledTask, IConfigurableScheduledTask
{
    private readonly ILogger<StartupTask> _logger;

    public StartupTask(ILogger<StartupTask> logger)
    {
        _logger = logger;
    }

    public static int RegisteredSections { get; private set; }

    public string Name => "Filmweb startup";

    public string Key => "FilmwebStartup";

    public string Description => "Registers Filmweb home screen sections with the Home Screen Sections plugin.";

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

        progress.Report(100);
        return Task.CompletedTask;
    }
}
