using Microsoft.AspNetCore.Mvc.ViewComponents;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using NoteHub.Web.ViewComponents;

namespace NoteHub.Tests;

public sealed class AdvertisementServingGateTests
{
    [Fact]
    public async Task AdsAreNotRenderedUnlessServerGateIsEnabled()
    {
        var configuration = new ConfigurationBuilder().Build();
        var component = new AdvertisementViewComponent(
            null!,
            NullLogger<AdvertisementViewComponent>.Instance,
            configuration);

        var result = await component.InvokeAsync("Homepage banner");

        Assert.IsType<ContentViewComponentResult>(result);
    }
}
