using System.Net.Sockets;
using Azure;
using Azure.Messaging.ServiceBus;
using ServiceBusEmulatorExplorer.Services;

namespace ServiceBusEmulatorExplorer.UnitTests.Services;

public sealed class EmulatorErrorTextTests
{
    public static TheoryData<Exception> Unreachable => new()
    {
        new HttpRequestException("Name or service not known (servicebus-emulator:5300)"),
        new AggregateException("Retry failed after 2 tries.", new HttpRequestException("Connection refused")),
        new ServiceBusException("Connection lost", ServiceBusFailureReason.ServiceCommunicationProblem),
        new ServiceBusException("Timed out", ServiceBusFailureReason.ServiceTimeout),
        new RequestFailedException(0, "No response", new SocketException(111)),
        new TimeoutException("The operation timed out")
    };

    [Theory]
    [MemberData(nameof(Unreachable))]
    public void EmulatorErrorText_unreachable_emulator_reads_as_a_short_sentence(Exception exception)
    {
        EmulatorError error = EmulatorErrorText.Describe(exception, "servicebus-emulator", 5300);

        error.Summary.ShouldBe("The emulator did not answer at servicebus-emulator:5300.");
        error.Detail.ShouldContain(exception.Message);
    }

    [Fact]
    public void EmulatorErrorText_keeps_every_inner_message_in_the_detail()
    {
        AggregateException exception =
            new("Retry failed after 2 tries.", new HttpRequestException("Connection refused"));

        EmulatorError error = EmulatorErrorText.Describe(exception, "localhost", 5672);

        error.Detail.ShouldBe(
            $"AggregateException: Retry failed after 2 tries. (Connection refused){Environment.NewLine}HttpRequestException: Connection refused");
    }

    [Fact]
    public void EmulatorErrorText_other_errors_show_their_first_line()
    {
        ServiceBusException exception = new("The messaging entity could not be found.\nTrackingId: 123",
            ServiceBusFailureReason.MessagingEntityNotFound);

        EmulatorError error = EmulatorErrorText.Describe(exception, "localhost", 5672);

        error.Summary.ShouldBe("The messaging entity could not be found.");
    }
}
