using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.Filmweb.Configuration;

/// <summary>
/// Plugin settings. Rating sources are "filmweb" (users' rating, 0-10) and "filmweb_critics" (critics' rating, 0-10);
/// "none" leaves a Jellyfin field alone.
/// </summary>
public class PluginConfiguration : BasePluginConfiguration
{
    // --- Which libraries the plugin works on --------------------------------------------------

    /// <summary>Gets or sets a value indicating whether every library is covered (then <see cref="SelectedLibraries"/> is ignored).</summary>
    public bool AllLibraries { get; set; } = true;

    /// <summary>Gets or sets the ids of the libraries (collection folders) whose movies and series get Filmweb ratings.</summary>
    public string[] SelectedLibraries { get; set; } = [];

    // --- What gets written into Jellyfin's own rating fields -----------------------------------

    /// <summary>Gets or sets the source of a movie's community rating (the star value).</summary>
    public string MovieCommunitySource { get; set; } = "filmweb";

    /// <summary>
    /// Gets or sets the source of a movie's critic rating. Jellyfin keeps that field on a 0-100 scale and shows it as a
    /// percentage (7.2 would read 72), so it is left alone by default; the critics' rating is shown 0-10 in the badge.
    /// </summary>
    public string MovieCriticSource { get; set; } = "none";

    public string SeriesCommunitySource { get; set; } = "filmweb";

    public string SeriesCriticSource { get; set; } = "none";

    /// <summary>
    /// Gets or sets a value indicating whether the scheduled task also fetches the Filmweb rating of every episode of the
    /// covered series and writes it into the episode's community rating (when series use the Filmweb users' rating).
    /// Episode pages and the player show episode ratings either way.
    /// </summary>
    public bool EpisodeRatings { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether ratings other metadata providers filled in may be overwritten.</summary>
    public bool OverwriteExistingRatings { get; set; } = true;

    /// <summary>Gets or sets how long fetched ratings stay valid before being refreshed.</summary>
    public int CacheDays { get; set; } = 30;

    /// <summary>Gets or sets the max number of titles fetched per scheduled run (0 = unlimited).</summary>
    public int MaxItemsPerRun { get; set; } = 0;

    // --- Web UI (requires the File Transformation plugin) ---------------------------------------

    public bool EnableWebUi { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether the star / tomato icons are replaced by the Filmweb logo.</summary>
    public bool ReplaceRatingIcons { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether the Filmweb badge (logo, rating, link) is shown on the detail page.</summary>
    public bool ShowRatingsPanel { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether Filmweb critics' ratings are used at all: in the badge, the player, the
    /// critics' home section and Jellyfin's rating fields. Off = only the users' rating exists for the plugin.
    /// </summary>
    public bool ShowCriticsRating { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether the Filmweb rating is shown in the video player's on-screen display.</summary>
    public bool ShowInPlayer { get; set; } = true;

    // --- Home screen sections (requires Home Screen Sections plugin) ----------------------------

    public bool EnableHomeSections { get; set; } = true;

    /// <summary>
    /// Gets or sets the home screen sections offered to users (they still pick which ones show up in "Modular Home").
    /// Keys: top:filmweb, top:filmweb_critics.
    /// </summary>
    public string[] HomeSections { get; set; } = ["top:filmweb"];
}
