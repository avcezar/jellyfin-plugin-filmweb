using Jellyfin.Plugin.Filmweb.Ratings;
using MediaBrowser.Controller.Dto;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Querying;

namespace Jellyfin.Plugin.Filmweb.Sections;

/// <summary>
/// Produces the items for a Filmweb home screen section. Instantiated by Home Screen Sections through
/// the host container (constructor parameters must be host-registered services).
/// </summary>
public sealed class SectionResultsHandler
{
    private const int MaxItems = 16;

    /// <summary>Titles with fewer votes than this are left out, so a single enthusiastic vote does not top the list.</summary>
    private const int MinUserVotes = 500;

    private readonly ILibraryManager _libraryManager;
    private readonly IUserManager _userManager;
    private readonly IDtoService _dtoService;
    private readonly RatingsCache _ratings;
    private readonly RatingsService _service;

    public SectionResultsHandler(ILibraryManager libraryManager, IUserManager userManager, IDtoService dtoService, RatingsCache ratings, RatingsService service)
    {
        _libraryManager = libraryManager;
        _userManager = userManager;
        _dtoService = dtoService;
        _ratings = ratings;
        _service = service;
    }

    /// <summary>
    /// Entry point called by Home Screen Sections. AdditionalData carries the section key.
    /// </summary>
    public QueryResult<BaseItemDto> GetResults(SectionPayload payload)
    {
        var user = _userManager.GetUserById(payload.UserId);
        var definition = SectionCatalog.Resolve(payload.AdditionalData ?? string.Empty);
        if (user is null || definition is null)
        {
            return new QueryResult<BaseItemDto>();
        }

        var minVotes = definition.Source == Model.RatingSources.Filmweb ? MinUserVotes : 0;
        var ids = _ratings.All
            .Select(t => (t.ItemId, Rating: t.Find(definition.Source)))
            .Where(x => x.Rating?.Score is not null && (x.Rating.Votes ?? int.MaxValue) >= minVotes)
            .OrderByDescending(x => x.Rating!.Value)
            .ThenByDescending(x => x.Rating!.Votes)
            .Select(x => x.ItemId);

        var items = new List<BaseItem>();
        foreach (var id in ids)
        {
            var item = _libraryManager.GetItemById(id);
            if (item is null || !item.IsVisible(user) || !_service.IsInSelectedLibraries(item))
            {
                continue;
            }

            items.Add(item);
            if (items.Count >= MaxItems)
            {
                break;
            }
        }

        var dtoOptions = new DtoOptions
        {
            Fields = [ItemFields.PrimaryImageAspectRatio, ItemFields.MediaSourceCount],
            ImageTypes = [ImageType.Primary, ImageType.Backdrop, ImageType.Thumb],
            ImageTypeLimit = 1,
        };
        return new QueryResult<BaseItemDto>(_dtoService.GetBaseItemDtos(items, dtoOptions, user));
    }
}
