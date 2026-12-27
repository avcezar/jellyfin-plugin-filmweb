using System.Globalization;
using System.Net.Mime;
using System.Reflection;
using System.Text.Json.Serialization;
using Jellyfin.Plugin.Filmweb.Configuration;
using Jellyfin.Plugin.Filmweb.Model;
using Jellyfin.Plugin.Filmweb.Ratings;
using Jellyfin.Plugin.Filmweb.Sections;
using Jellyfin.Plugin.Filmweb.Web;
using MediaBrowser.Common.Api;
using MediaBrowser.Controller.Library;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.Filmweb.Api;

/// <summary>
/// HTTP API used by the injected web client and by the settings page.
/// </summary>
[ApiController]
[Route("FilmwebRatings")]
[Produces(MediaTypeNames.Application.Json)]
public sealed class FilmwebRatingsController : ControllerBase
{
    private const string ResourcePrefix = "Jellyfin.Plugin.Filmweb.Web.";
    private readonly RatingsService _ratings;
    private readonly ILibraryManager _libraryManager;
    private readonly RatingsCache _cache;

    public FilmwebRatingsController(RatingsService ratings, ILibraryManager libraryManager, RatingsCache cache)
    {
        _ratings = ratings;
        _libraryManager = libraryManager;
        _cache = cache;
    }

    // ---- Static files for the web client (no auth: index.html loads them before login) ----

    [HttpGet("Client/{fileName}")]
    [AllowAnonymous]
    [ResponseCache(Duration = 3600)]
    public IActionResult GetClientFile(string fileName) => ServeEmbedded("Client." + fileName);

    [HttpGet("Assets/{fileName}")]
    [AllowAnonymous]
    [ResponseCache(Duration = 86400)]
    public IActionResult GetAsset(string fileName) => ServeEmbedded("Assets." + fileName);

    /// <summary>Settings the client needs (no secrets).</summary>
    [HttpGet("ClientSettings")]
    [AllowAnonymous]
    public ActionResult<ClientSettingsDto> GetClientSettings()
    {
        var cfg = Plugin.Instance?.Configuration ?? new PluginConfiguration();
        return new ClientSettingsDto
        {
            ReplaceRatingIcons = cfg.ReplaceRatingIcons,
            ShowRatingsPanel = cfg.ShowRatingsPanel,
            ShowCriticsRating = cfg.ShowCriticsRating,
            ShowInPlayer = cfg.ShowInPlayer,
            Sources = RatingSources.All.Select(s => new SourceDto { Key = s.Key, Name = s.DisplayName, Icon = s.Icon, Max = s.NativeMax }).ToList(),
            Version = Plugin.Instance?.Version.ToString() ?? "0",
        };
    }

    // ---- Per item data ----

    [HttpGet("Items/{itemId}")]
    [Authorize]
    public ActionResult<ItemRatingsDto> GetItem([FromRoute] Guid itemId)
    {
        var cached = _ratings.GetCached(itemId);
        if (cached is null)
        {
            return new ItemRatingsDto { ItemId = itemId, Found = false };
        }

        // the stored applied sources are only set when a refresh writes the item, so they are recomputed from the current settings
        var item = _libraryManager.GetItemById(itemId);
        var applied = item is null
            ? (cached.AppliedCommunitySource, cached.AppliedCriticSource)
            : RatingsService.AppliedSources(item, cached, Plugin.Instance?.Configuration ?? new PluginConfiguration());
        return new ItemRatingsDto
        {
            ItemId = itemId,
            Found = true,
            FetchedUtc = cached.FetchedUtc,
            FilmwebId = cached.Ids.GetValueOrDefault("filmweb"),
            Ratings = cached.Ratings.Where(r => r.Score.HasValue).ToList(),
            AppliedCommunitySource = applied.Item1,
            AppliedCriticSource = applied.Item2,
        };
    }

    /// <summary>Forces a fresh fetch for one item.</summary>
    [HttpPost("Items/{itemId}/Refresh")]
    [Authorize(Policy = Policies.RequiresElevation)]
    public async Task<ActionResult<RefreshDto>> RefreshItem([FromRoute] Guid itemId, CancellationToken cancellationToken)
    {
        var item = _libraryManager.GetItemById(itemId);
        if (item is null)
        {
            return NotFound();
        }

        var outcome = await _ratings.RefreshAsync(item, force: true, cancellationToken).ConfigureAwait(false);
        return new RefreshDto { Outcome = outcome.ToString(), Ratings = _ratings.GetCached(itemId)?.Ratings ?? [] };
    }

    /// <summary>Captions for home screen cards of the Filmweb sections: the rating and vote count.</summary>
    [HttpPost("Cards")]
    [Authorize]
    public ActionResult<CardsDto> GetCards([FromBody] CardsRequestDto body)
    {
        var dto = new CardsDto();
        var definition = SectionCatalog.Resolve(body.Section ?? string.Empty);
        if (definition is null)
        {
            return dto;
        }

        foreach (var id in body.ItemIds.Distinct().Take(64))
        {
            var r = _ratings.GetCached(id)?.Find(definition.Source);
            if (r?.Value is not { } value)
            {
                continue;
            }

            var caption = "Filmweb " + value.ToString("0.0", CultureInfo.InvariantCulture) + (r.Votes.HasValue ? " (" + FormatVotes(r.Votes.Value) + ")" : string.Empty);
            dto.Items[id] = new CardDto { Caption = caption };
        }

        return dto;
    }

    /// <summary>Sections the plugin registered.</summary>
    [HttpGet("Sections")]
    [Authorize]
    public ActionResult<List<SectionDto>> GetSections()
    {
        var list = new List<SectionDto>();
        foreach (var key in SectionCatalog.ConfiguredKeys())
        {
            var def = SectionCatalog.Resolve(key);
            if (def is not null)
            {
                list.Add(new SectionDto { Id = SectionCatalog.SectionId(def.Key), Key = def.Key, Title = def.DisplayText });
            }
        }

        return list;
    }

    // ---- Settings page helpers ----

    [HttpGet("Status")]
    [Authorize(Policy = Policies.RequiresElevation)]
    public ActionResult<StatusDto> GetStatus()
    {
        return new StatusDto
        {
            FileTransformationInstalled = FileTransformationBridge.IsInstalled(),
            WebUiActive = WebTransformHost.IsActive,
            CachedItems = _cache.Count,
            MatchedItems = _cache.All.Count(t => t.Ratings.Count > 0),
            HomeScreenSectionsInstalled = HomeSectionsBridge.IsInstalled(),
            RegisteredSections = Tasks.StartupTask.RegisteredSections,
            Version = Plugin.Instance?.Version.ToString() ?? "0",
        };
    }

    private static string FormatVotes(int v) => v >= 1_000_000 ? (v / 1_000_000.0).ToString("0.#", CultureInfo.InvariantCulture) + "M" : v >= 1000 ? (v / 1000) + "k" : v.ToString(CultureInfo.InvariantCulture);

    private IActionResult ServeEmbedded(string relative)
    {
        if (relative.Contains("..", StringComparison.Ordinal) || relative.Contains('/', StringComparison.Ordinal))
        {
            return BadRequest();
        }

        var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourcePrefix + relative);
        if (stream is null)
        {
            return NotFound();
        }

        var contentType = Path.GetExtension(relative).ToLowerInvariant() switch
        {
            ".js" => "application/javascript",
            ".css" => "text/css",
            ".svg" => "image/svg+xml",
            ".png" => "image/png",
            ".json" => MediaTypeNames.Application.Json,
            _ => MediaTypeNames.Application.Octet,
        };
        return File(stream, contentType);
    }

    public sealed class ClientSettingsDto
    {
        [JsonPropertyName("replaceRatingIcons")]
        public bool ReplaceRatingIcons { get; set; }

        [JsonPropertyName("showRatingsPanel")]
        public bool ShowRatingsPanel { get; set; }

        [JsonPropertyName("showCriticsRating")]
        public bool ShowCriticsRating { get; set; }

        [JsonPropertyName("showInPlayer")]
        public bool ShowInPlayer { get; set; }

        [JsonPropertyName("sources")]
        public List<SourceDto> Sources { get; set; } = [];

        [JsonPropertyName("version")]
        public string Version { get; set; } = string.Empty;
    }

    public sealed class SourceDto
    {
        [JsonPropertyName("key")]
        public string Key { get; set; } = string.Empty;

        [JsonPropertyName("name")]
        public string Name { get; set; } = string.Empty;

        [JsonPropertyName("icon")]
        public string Icon { get; set; } = string.Empty;

        [JsonPropertyName("max")]
        public double Max { get; set; }
    }

    public sealed class ItemRatingsDto
    {
        [JsonPropertyName("itemId")]
        public Guid ItemId { get; set; }

        [JsonPropertyName("found")]
        public bool Found { get; set; }

        [JsonPropertyName("fetchedUtc")]
        public DateTimeOffset? FetchedUtc { get; set; }

        [JsonPropertyName("filmwebId")]
        public string? FilmwebId { get; set; }

        [JsonPropertyName("ratings")]
        public List<RatingEntry> Ratings { get; set; } = [];

        [JsonPropertyName("appliedCommunitySource")]
        public string? AppliedCommunitySource { get; set; }

        [JsonPropertyName("appliedCriticSource")]
        public string? AppliedCriticSource { get; set; }
    }

    public sealed class RefreshDto
    {
        [JsonPropertyName("outcome")]
        public string Outcome { get; set; } = string.Empty;

        [JsonPropertyName("ratings")]
        public List<RatingEntry> Ratings { get; set; } = [];
    }

    public sealed class StatusDto
    {
        [JsonPropertyName("fileTransformationInstalled")]
        public bool FileTransformationInstalled { get; set; }

        [JsonPropertyName("webUiActive")]
        public bool WebUiActive { get; set; }

        [JsonPropertyName("cachedItems")]
        public int CachedItems { get; set; }

        [JsonPropertyName("matchedItems")]
        public int MatchedItems { get; set; }

        [JsonPropertyName("homeScreenSectionsInstalled")]
        public bool HomeScreenSectionsInstalled { get; set; }

        [JsonPropertyName("registeredSections")]
        public int RegisteredSections { get; set; }

        [JsonPropertyName("version")]
        public string Version { get; set; } = string.Empty;
    }

    public sealed class CardsRequestDto
    {
        [JsonPropertyName("section")]
        public string? Section { get; set; }

        [JsonPropertyName("itemIds")]
        public List<Guid> ItemIds { get; set; } = [];
    }

    public sealed class CardsDto
    {
        [JsonPropertyName("items")]
        public Dictionary<Guid, CardDto> Items { get; set; } = new();
    }

    public sealed class CardDto
    {
        [JsonPropertyName("caption")]
        public string Caption { get; set; } = string.Empty;
    }

    public sealed class SectionDto
    {
        [JsonPropertyName("id")]
        public string Id { get; set; } = string.Empty;

        [JsonPropertyName("key")]
        public string Key { get; set; } = string.Empty;

        [JsonPropertyName("title")]
        public string Title { get; set; } = string.Empty;
    }
}
