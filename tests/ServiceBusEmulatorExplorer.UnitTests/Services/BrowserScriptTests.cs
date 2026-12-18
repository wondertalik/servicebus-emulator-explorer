using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;
using ServiceBusEmulatorExplorer.Services;

namespace ServiceBusEmulatorExplorer.UnitTests.Services;

public sealed class BrowserScriptTests : IDisposable
{
    private const string Marker = "body-marker-5c1e";

    private readonly BunitJSInterop _interop = new();

    private readonly BunitJSModuleInterop _module;

    private readonly CaptureLoggerProvider _capture = new();

    private readonly ILoggerFactory _loggers;

    public BrowserScriptTests()
    {
        _module = _interop.SetupModule(BrowserScript.ModulePath);
        _loggers = LoggerFactory.Create(logging => logging.SetMinimumLevel(LogLevel.Trace).AddProvider(_capture));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Copy_returns_what_the_browser_answers(bool accepted)
    {
        _module.Setup<bool>("copyText", _ => true).SetResult(accepted);

        bool copied = await Script().CopyTextAsync("some text");

        copied.ShouldBe(accepted);
        _module.VerifyInvoke("copyText").Arguments.ShouldBe(["some text"]);
    }

    [Fact]
    public async Task Copy_that_throws_returns_false_and_logs_only_the_error_type()
    {
        _module.Setup<bool>("copyText", _ => true).SetException(new JSException("quoted " + Marker));

        bool copied = await Script().CopyTextAsync(Marker);

        copied.ShouldBeFalse();
        _capture.Entries.ShouldContain(entry => entry.Contains("copyText") && entry.Contains(nameof(JSException)));
        _capture.Entries.ShouldAllBe(entry => !entry.Contains(Marker));
    }

    [Fact]
    public async Task Reads_and_writes_fall_back_when_the_script_throws()
    {
        _module.Setup<string?>("read", _ => true).SetException(new JSException("blocked"));
        _module.Setup<bool>("write", _ => true).SetException(new JSException("blocked"));
        _module.Setup<BrowserTimeZone?>("timeZone").SetException(new JSException("blocked"));
        BrowserScript script = Script();

        (await script.ReadAsync("theme")).ShouldBeNull();
        (await script.WriteAsync("theme", "dark")).ShouldBeFalse();
        (await script.TimeZoneAsync()).ShouldBeNull();
    }

    [Fact]
    public async Task Resizing_calls_fall_back_when_the_script_throws()
    {
        _module.Setup<double?>("viewportRem").SetException(new JSException("blocked"));
        _module.Setup<bool>("trackResize", _ => true).SetException(new JSException("blocked"));
        BrowserScript script = Script();
        using DotNetObjectReference<object> target = DotNetObjectReference.Create(new object());

        (await script.ViewportRemAsync()).ShouldBeNull();
        (await script.TrackResizeAsync(new ElementReference("handle"), target)).ShouldBeFalse();
    }

    [Fact]
    public async Task Closing_dropdowns_on_resize_is_set_up_in_the_browser()
    {
        _module.Setup<bool>("closeDropdownsOnResize", _ => true).SetResult(true);

        (await Script().CloseDropdownsOnResizeAsync()).ShouldBeTrue();

        _module.VerifyInvoke("closeDropdownsOnResize");
    }

    [Fact]
    public async Task Closing_dropdowns_on_resize_falls_back_when_the_script_throws()
    {
        _module.Setup<bool>("closeDropdownsOnResize", _ => true).SetException(new JSException("blocked"));

        (await Script().CloseDropdownsOnResizeAsync()).ShouldBeFalse();
    }

    [Fact]
    public async Task Space_on_message_rows_is_set_up_in_the_browser()
    {
        _module.Setup<bool>("openRowsWithSpace", _ => true).SetResult(true);

        (await Script().OpenRowsWithSpaceAsync()).ShouldBeTrue();

        _module.VerifyInvoke("openRowsWithSpace");
    }

    [Fact]
    public async Task Space_on_message_rows_falls_back_when_the_script_throws()
    {
        _module.Setup<bool>("openRowsWithSpace", _ => true).SetException(new JSException("blocked"));

        (await Script().OpenRowsWithSpaceAsync()).ShouldBeFalse();
    }

    [Fact]
    public async Task Viewport_width_is_what_the_browser_answers()
    {
        _module.Setup<double?>("viewportRem").SetResult(90);

        (await Script().ViewportRemAsync()).ShouldBe(90);
    }

    [Fact]
    public async Task The_module_is_imported_once_for_every_call()
    {
        _module.Setup<string?>("read", _ => true).SetResult("dark");
        _module.Setup<bool>("write", _ => true).SetResult(true);
        _module.Setup<bool>("copyText", _ => true).SetResult(true);
        BrowserScript script = Script();

        (await script.ReadAsync("theme")).ShouldBe("dark");
        (await script.WriteAsync("theme", "light")).ShouldBeTrue();
        await script.CopyTextAsync("x");

        _interop.Invocations["import"].Count.ShouldBe(1);
    }

    public void Dispose()
    {
        _loggers.Dispose();
    }

    private BrowserScript Script()
    {
        return new BrowserScript(_interop.JSRuntime, _loggers.CreateLogger<BrowserScript>());
    }
}
