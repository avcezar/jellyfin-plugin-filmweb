using Jellyfin.Plugin.Filmweb.Model;

namespace Jellyfin.Plugin.Filmweb.Sections;

/// <summary>
/// A home screen section: the highest rated titles of one Filmweb rating. Keys: "top:filmweb", "top:filmweb_critics".
/// </summary>
public sealed record SectionDefinition(string Key, string DisplayText, string Source);

public static class SectionCatalog
{
    /// <summary>Gets the configured section keys that are currently valid (the critics' section only while critics are shown).</summary>
    public static IReadOnlyList<string> ConfiguredKeys() => (Plugin.Instance?.Configuration.HomeSections ?? []).Where(k => Resolve(k) is not null).ToList();

    public static SectionDefinition? Resolve(string key)
    {
        key = (key ?? string.Empty).Trim().ToLowerInvariant();
        var definition = key switch
        {
            "top:filmweb" => new SectionDefinition(key, "Najwyżej oceniane na Filmwebie", RatingSources.Filmweb),
            "top:filmweb_critics" => new SectionDefinition(key, "Najwyżej oceniane przez krytyków Filmwebu", RatingSources.FilmwebCritics),
            _ => null,
        };
        return definition is not null && Ratings.RatingsService.IsShown(definition.Source) ? definition : null;
    }

    /// <summary>Stable id for the section; Home Screen Sections keys registrations by it.</summary>
    public static string SectionId(string key) => "filmweb-" + key.ToLowerInvariant().Replace(':', '-').Replace('_', '-');
}
