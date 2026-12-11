using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NoteHub.Infrastructure.Data;

namespace NoteHub.Web.ViewComponents;

public sealed class AdvertisementViewComponent(
    NoteHubDbContext db,
    ILogger<AdvertisementViewComponent> logger,
    IConfiguration configuration) : ViewComponent
{
    private static readonly Regex PublisherIdPattern = new("^ca-pub-\\d{10,20}$", RegexOptions.Compiled);
    private static readonly Regex AdUnitIdPattern = new("^\\d{5,20}$", RegexOptions.Compiled);

    public async Task<IViewComponentResult> InvokeAsync(string placement, CancellationToken cancellationToken = default)
    {
        if (!configuration.GetValue<bool>("Ads:ServingEnabled"))
        {
            return Content("");
        }

        NoteHub.Core.Entities.AdSetting? setting;
        try
        {
            setting = await db.AdSettings.AsNoTracking()
                .FirstOrDefaultAsync(x => x.Placement == placement && x.IsEnabled, cancellationToken);
        }
        catch (NpgsqlException exception)
        {
            logger.LogError(exception, "Could not load advertisement placement {Placement}", placement);
            return Content("");
        }
        if (setting is null ||
            setting.PublisherId is null ||
            setting.AdUnitId is null ||
            !PublisherIdPattern.IsMatch(setting.PublisherId) ||
            !AdUnitIdPattern.IsMatch(setting.AdUnitId))
        {
            return Content("");
        }

        return View(setting);
    }
}
