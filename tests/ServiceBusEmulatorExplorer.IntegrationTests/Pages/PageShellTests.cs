using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;
using ServiceBusEmulatorExplorer.IntegrationTests.Fixtures;

namespace ServiceBusEmulatorExplorer.IntegrationTests.Pages;

public sealed class PageShellTests(ITestContextAccessor testContextAccessor)
{
    [Fact]
    public async Task A_page_shows_a_placeholder_and_hides_its_content_until_the_fluent_elements_are_defined()
    {
        CancellationToken cancellationToken = testContextAccessor.Current.CancellationToken;
        await using WebApplicationFactory<Program> factory = ExplorerFactory.Create(new Dictionary<string, string?>
        {
            ["Emulator:Host"] = "emulator.invalid"
        });
        using HttpClient client = factory.CreateClient();

        using HttpResponseMessage response = await client.GetAsync("/queues", cancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        string html = await response.Content.ReadAsStringAsync(cancellationToken);
        string head = html[..html.IndexOf("</head>", StringComparison.Ordinal)];
        // Without this the prerendered page shows unstyled on a white background while Fluent's script loads.
        head.ShouldContain("html:not([data-explorer-ready]) body > :not(.page-skeleton)");
        head.ShouldContain("customElements.whenDefined(\"fluent-button\")");
        // The page must show even when that script never loads.
        head.ShouldContain("setTimeout(showPage, 3000)");
        // The placeholder shows meanwhile; it says nothing to a screen reader and goes away with the gate.
        html.ShouldContain("<div class=\"page-skeleton\" aria-hidden=\"true\">");
        head.ShouldContain("html[data-explorer-ready] .page-skeleton");
    }
}
