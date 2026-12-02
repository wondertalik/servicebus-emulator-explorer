using System.Net.Sockets;
using Azure.Messaging.ServiceBus;
using ServiceBusEmulatorExplorer.Configuration;
using ServiceBusEmulatorExplorer.Mcp;
using ServiceBusEmulatorExplorer.Services;

namespace ServiceBusEmulatorExplorer.UnitTests.Mcp;

public sealed class ToolErrorFilterTests
{
    private static readonly EmulatorOptions Emulator = new() { Host = "emulator", AmqpPort = 5672, HttpPort = 5300 };

    [Fact]
    public void ToolErrorFilter_returns_the_message_of_an_argument_error()
    {
        ToolErrorFilter.Describe(new ToolArgumentException("maxCount", "maxCount must be between 1 and 100."),
            Emulator).ShouldBe("maxCount must be between 1 and 100.");
    }

    [Fact]
    public void ToolErrorFilter_returns_the_message_of_a_refusal()
    {
        ToolErrorFilter.Describe(new WriteRefusedException(WriteRefusal.SessionEntity, "queue x requires sessions."),
            Emulator).ShouldBe("queue x requires sessions.");
    }

    [Fact]
    public void ToolErrorFilter_names_an_unknown_entity()
    {
        ServiceBusException notFound = new("gone", ServiceBusFailureReason.MessagingEntityNotFound);

        ToolErrorFilter.Describe(new InvalidOperationException("wrapped", notFound), Emulator)
            .ShouldBe(
                "That queue, topic or subscription does not exist on the emulator. list_entities shows the names.");
    }

    [Theory]
    [MemberData(nameof(Unreachable))]
    public void ToolErrorFilter_says_where_the_emulator_did_not_answer_and_how_to_fix_it(Exception exception)
    {
        ToolErrorFilter.Describe(exception, Emulator).ShouldBe(
            "The emulator did not answer at emulator (AMQP port 5672, HTTP port 5300). Check that it is running, " +
            "and that EMULATOR_HOST, EMULATOR_AMQP_PORT and EMULATOR_HTTP_PORT point at it.");
    }

    public static TheoryData<Exception> Unreachable => new()
    {
        new ServiceBusException("down", ServiceBusFailureReason.ServiceCommunicationProblem),
        new HttpRequestException("refused", new SocketException((int) SocketError.ConnectionRefused)),
        new TimeoutException("slow")
    };

    [Fact]
    public void ToolErrorFilter_leaves_anything_unexpected_to_the_sdk()
    {
        ToolErrorFilter.Describe(new InvalidOperationException("bug"), Emulator).ShouldBeNull();
        ToolErrorFilter.Describe(new ServiceBusException("quota", ServiceBusFailureReason.QuotaExceeded), Emulator)
            .ShouldBeNull();
    }

    [Fact]
    public void ToolErrorFilter_error_result_has_isError_and_one_text_block()
    {
        ToolErrorFilter.Error("message").IsError.ShouldBe(true);
        ToolErrorFilter.Error("message").Content.ShouldHaveSingleItem();
    }
}
