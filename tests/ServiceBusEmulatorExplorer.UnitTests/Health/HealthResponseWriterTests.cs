using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using ServiceBusEmulatorExplorer.Health;

namespace ServiceBusEmulatorExplorer.UnitTests.Health;

public sealed class HealthResponseWriterTests(ITestContextAccessor testContextAccessor)
{
    [Fact]
    public async Task Healthy_report_is_written_as_json_with_every_check()
    {
        HealthReport report = new(
            new Dictionary<string, HealthReportEntry>
            {
                ["self"] = new(HealthStatus.Healthy, "Process is up", TimeSpan.FromMilliseconds(3), null, null)
            },
            TimeSpan.FromMilliseconds(5));

        (HttpContext context, JsonElement json) = await WriteAsync(report);

        context.Response.ContentType.ShouldBe("application/json; charset=utf-8");
        json.GetProperty("status").GetString().ShouldBe("Healthy");
        json.GetProperty("totalDuration").GetString().ShouldBe("00:00:00.0050000");
        JsonElement check = json.GetProperty("checks").EnumerateArray().ShouldHaveSingleItem();
        check.GetProperty("name").GetString().ShouldBe("self");
        check.GetProperty("status").GetString().ShouldBe("Healthy");
        check.GetProperty("duration").GetString().ShouldBe("00:00:00.0030000");
        check.GetProperty("description").GetString().ShouldBe("Process is up");
        check.TryGetProperty("error", out _).ShouldBeFalse();
    }

    [Fact]
    public async Task Failing_check_carries_its_error()
    {
        HealthReport report = new(
            new Dictionary<string, HealthReportEntry>
            {
                ["emulator"] = new(
                    HealthStatus.Unhealthy,
                    "Emulator /health did not answer",
                    TimeSpan.FromSeconds(1),
                    new HttpRequestException("Connection refused"),
                    null)
            },
            TimeSpan.FromSeconds(1));

        (_, JsonElement json) = await WriteAsync(report);

        json.GetProperty("status").GetString().ShouldBe("Unhealthy");
        JsonElement check = json.GetProperty("checks")[0];
        check.GetProperty("status").GetString().ShouldBe("Unhealthy");
        check.GetProperty("description").GetString().ShouldBe("Emulator /health did not answer");
        check.GetProperty("error").GetString().ShouldBe("Connection refused");
    }

    [Fact]
    public async Task Check_without_description_falls_back_to_the_error_message()
    {
        HealthReport report = new(
            new Dictionary<string, HealthReportEntry>
            {
                ["emulator"] = new(HealthStatus.Unhealthy, null, TimeSpan.Zero, new TimeoutException("Timed out"), null)
            },
            TimeSpan.Zero);

        (_, JsonElement json) = await WriteAsync(report);

        json.GetProperty("checks")[0].GetProperty("description").GetString().ShouldBe("Timed out");
    }

    private async Task<(HttpContext Context, JsonElement Json)> WriteAsync(HealthReport report)
    {
        DefaultHttpContext context = new();
        context.RequestAborted = testContextAccessor.Current.CancellationToken;
        using MemoryStream body = new();
        context.Response.Body = body;

        await HealthResponseWriter.WriteAsync(context, report);

        using JsonDocument document = JsonDocument.Parse(body.ToArray());
        return (context, document.RootElement.Clone());
    }
}
