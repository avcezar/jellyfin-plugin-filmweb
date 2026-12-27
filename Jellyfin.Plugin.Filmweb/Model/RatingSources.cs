namespace Jellyfin.Plugin.Filmweb.Model;

/// <summary>
/// The two Filmweb ratings and their display metadata.
/// </summary>
public static class RatingSources
{
    public const string Filmweb = "filmweb";
    public const string FilmwebCritics = "filmweb_critics";

    public sealed record SourceInfo(string Key, string DisplayName, string Icon, double NativeMax);

    /// <summary>
    /// Gets the known sources in display order. Icon is the file name under Web/Assets.
    /// </summary>
    public static readonly IReadOnlyList<SourceInfo> All =
    [
        new(Filmweb, "Filmweb", "filmweb.png", 10),
        new(FilmwebCritics, "Filmweb – krytycy", "filmweb.png", 10),
    ];

    public static SourceInfo? Get(string? key) =>
        key is null ? null : All.FirstOrDefault(s => string.Equals(s.Key, key, StringComparison.OrdinalIgnoreCase));

    public static string Normalize(string? key) => (key ?? string.Empty).Trim().ToLowerInvariant();

    /// <summary>Converts a native-scale value to 0..100.</summary>
    public static int? ToScore(string source, double? value)
    {
        if (!value.HasValue)
        {
            return null;
        }

        var max = Get(source)?.NativeMax ?? 10;
        return (int)Math.Round(value.Value / max * 100.0, MidpointRounding.AwayFromZero);
    }
}
