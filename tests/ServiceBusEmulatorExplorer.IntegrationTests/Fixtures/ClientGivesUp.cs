using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace ServiceBusEmulatorExplorer.IntegrationTests.Fixtures;

/// <summary>
/// Makes "the client gives up in the middle of a tool call" exact instead of timed. When the app logs the entry
/// that marks the middle, the client's call is cancelled on the logging thread, and that thread waits until the
/// server has seen the request abort. The work then goes on with its cancellation already requested, so it can
/// neither finish first nor be stopped before it started.
/// </summary>
public sealed class ClientGivesUp : IStartupFilter
{
    private readonly Lock _lock = new();

    private CancellationToken _requestAborted;

    private int _fired;

    /// <summary>
    /// True once the server saw the abort while the work was held at the marked entry.
    /// </summary>
    public bool ServerSawTheAbort { get; private set; }

    /// <summary>
    /// Cancels <paramref name="client"/> at the first entry that matches <paramref name="middle"/>.
    /// </summary>
    public void At(CapturingLoggerProvider capture, Func<CapturedLog, bool> middle, CancellationTokenSource client)
    {
        capture.OnEntry = entry =>
        {
            if (!middle(entry) || Interlocked.Exchange(ref _fired, 1) == 1)
            {
                return;
            }

            CancellationToken requestAborted;
            lock (_lock)
            {
                requestAborted = _requestAborted;
            }

            client.Cancel();
            ServerSawTheAbort = requestAborted.WaitHandle.WaitOne(TimeSpan.FromSeconds(30));
        };
    }

    /// <summary>
    /// Remembers the abort token of the latest MCP request: the tool call in flight when the entry is logged.
    /// </summary>
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next)
    {
        return app =>
        {
            app.Use(async (context, following) =>
            {
                if (context.Request.Path.StartsWithSegments("/mcp"))
                {
                    lock (_lock)
                    {
                        _requestAborted = context.RequestAborted;
                    }
                }

                await following(context);
            });
            next(app);
        };
    }

    /// <summary>
    /// Adds the probe to an app under test.
    /// </summary>
    public void AddTo(IWebHostBuilder builder)
    {
        builder.ConfigureServices(services => services.AddSingleton<IStartupFilter>(this));
    }
}
