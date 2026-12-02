using Azure.Messaging.ServiceBus;
using Microsoft.Extensions.Options;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using ServiceBusEmulatorExplorer.Configuration;
using ServiceBusEmulatorExplorer.Services;

namespace ServiceBusEmulatorExplorer.Mcp;

/// <summary>
/// Call-tool filter: the explorer's own refusals and argument errors, an unknown entity and an emulator that does
/// not answer become a tool result with <c>isError</c> and a message the agent can act on. Anything else is left to
/// the SDK, which answers with its generic error and logs the exception.
/// </summary>
public static class ToolErrorFilter
{
    public static McpRequestHandler<CallToolRequestParams, CallToolResult> Create(
        McpRequestHandler<CallToolRequestParams, CallToolResult> next)
    {
        return async (context, cancellationToken) =>
        {
            try
            {
                return await next(context, cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException
                                              && Describe(exception, Emulator(context.Services)) is { } message)
            {
                // The kind only: messages are short and safe, but the log keeps to tool name and outcome.
                ILoggerFactory? loggers = context.Services?.GetService<ILoggerFactory>();
                loggers?.CreateLogger(typeof(ToolErrorFilter).FullName!)
                    .LogInformation("Tool {Tool} returned an error result: {Kind}", context.Params.Name,
                        Kind(exception));
                return Error(message);
            }
        };
    }

    /// <summary>
    /// The message for an expected failure, or null when the exception is unexpected.
    /// </summary>
    public static string? Describe(Exception exception, EmulatorOptions? emulator)
    {
        return exception switch
        {
            ToolArgumentException argument => argument.Message,
            WriteRefusedException refused => refused.Message,
            _ when IsEntityNotFound(exception) =>
                "That queue, topic or subscription does not exist on the emulator. list_entities shows the names.",
            _ when EmulatorErrorText.IsUnreachable(exception) => Unreachable(emulator),
            _ => null
        };
    }

    public static CallToolResult Error(string message)
    {
        return new CallToolResult { IsError = true, Content = [new TextContentBlock { Text = message }] };
    }

    private static string Unreachable(EmulatorOptions? emulator)
    {
        string where = emulator is null
            ? ""
            : $" at {emulator.Host} (AMQP port {emulator.AmqpPort}, HTTP port {emulator.HttpPort})";
        return $"The emulator did not answer{where}. Check that it is running, and that " +
               $"{ExplorerSettings.EmulatorHost.Variable}, {ExplorerSettings.EmulatorAmqpPort.Variable} and " +
               $"{ExplorerSettings.EmulatorHttpPort.Variable} point at it.";
    }

    private static bool IsEntityNotFound(Exception exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            if (current is ServiceBusException { Reason: ServiceBusFailureReason.MessagingEntityNotFound })
            {
                return true;
            }
        }

        return false;
    }

    private static string Kind(Exception exception)
    {
        return exception switch
        {
            ToolArgumentException argument => $"invalid argument {argument.Argument}",
            WriteRefusedException refused => $"refused ({refused.Reason})",
            _ when IsEntityNotFound(exception) => "entity not found",
            _ => "emulator unreachable"
        };
    }

    private static EmulatorOptions? Emulator(IServiceProvider? services)
    {
        return services?.GetService<IOptions<EmulatorOptions>>()?.Value;
    }
}
