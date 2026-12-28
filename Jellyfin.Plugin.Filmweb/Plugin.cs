using System.Globalization;
using Jellyfin.Plugin.Filmweb.Configuration;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Serialization;

namespace Jellyfin.Plugin.Filmweb;

/// <summary>
/// Filmweb ratings for movies and series: fetched from Filmweb, written into Jellyfin and shown in the web interface.
/// </summary>
public sealed class Plugin : BasePlugin<PluginConfiguration>, IHasWebPages
{
    public static readonly Guid PluginId = Guid.Parse("4124793b-3eb2-4071-afc6-c97aebab613d");

    public Plugin(IApplicationPaths applicationPaths, IXmlSerializer xmlSerializer)
        : base(applicationPaths, xmlSerializer)
    {
        Instance = this;
        CacheFolderPath = Path.Combine(applicationPaths.DataPath, "filmweb");
        Directory.CreateDirectory(CacheFolderPath);
    }

    public static Plugin? Instance { get; private set; }

    public override string Name => "Filmweb";

    public override Guid Id => PluginId;

    public override string Description => "Filmweb ratings (users and critics) on movie and series pages and in the player, linking to Filmweb.";

    /// <summary>
    /// Gets the folder used for the ratings cache (under Jellyfin's data path).
    /// </summary>
    public string CacheFolderPath { get; }

    public IEnumerable<PluginPageInfo> GetPages()
    {
        return
        [
            new PluginPageInfo
            {
                Name = Name,
                DisplayName = "Filmweb",
                EmbeddedResourcePath = string.Format(CultureInfo.InvariantCulture, "{0}.Configuration.configPage.html", GetType().Namespace),

                // a "Filmweb" entry in the dashboard's side menu, straight to these settings
                EnableInMainMenu = true,
                MenuIcon = "star",
            },
        ];
    }
}
