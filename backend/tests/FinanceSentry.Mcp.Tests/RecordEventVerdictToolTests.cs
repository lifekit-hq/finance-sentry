using FinanceSentry.Core.Cqrs;
using FinanceSentry.Mcp.Tools;
using FinanceSentry.Modules.Events.Application.Commands;
using FluentAssertions;
using Moq;
using Xunit;

namespace FinanceSentry.Mcp.Tests;

public sealed class RecordEventVerdictToolTests
{
    private static readonly Guid UserId = Guid.NewGuid();

    private readonly Mock<ICommandHandler<RecordEventVerdictCommand, bool>> _handler = new();

    private RecordEventVerdictTool CreateTool(Guid? resolvedUserId = null)
        => new(_handler.Object, new FakeIdentityResolver { ResolvedUserId = resolvedUserId });

    [Fact]
    public async Task ExecuteAsync_ReturnsNotRecorded_WhenIdentityUnresolved()
    {
        var result = await CreateTool().ExecuteAsync(Guid.NewGuid(), "verdict", true);

        result.Recorded.Should().BeFalse();
        _handler.Verify(h => h.Handle(It.IsAny<RecordEventVerdictCommand>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ExecuteAsync_PassesTheIdentityAndArguments_ToTheCommand()
    {
        var eventId = Guid.NewGuid();
        RecordEventVerdictCommand? captured = null;
        _handler.Setup(h => h.Handle(It.IsAny<RecordEventVerdictCommand>(), It.IsAny<CancellationToken>()))
            .Callback<RecordEventVerdictCommand, CancellationToken>((c, _) => captured = c)
            .ReturnsAsync(true);

        var result = await CreateTool(UserId).ExecuteAsync(eventId, "Priced in; no action.", false);

        result.Recorded.Should().BeTrue();
        captured!.UserId.Should().Be(UserId);
        captured.EventId.Should().Be(eventId);
        captured.Verdict.Should().Be("Priced in; no action.");
        captured.Notified.Should().BeFalse();
        captured.Acknowledge.Should().BeFalse();
    }

    // Issue #1561: the agent reaches the one-transaction ack plus verdict through this argument.
    [Fact]
    public async Task ExecuteAsync_PassesAcknowledge_ToTheCommand()
    {
        RecordEventVerdictCommand? captured = null;
        _handler.Setup(h => h.Handle(It.IsAny<RecordEventVerdictCommand>(), It.IsAny<CancellationToken>()))
            .Callback<RecordEventVerdictCommand, CancellationToken>((c, _) => captured = c)
            .ReturnsAsync(true);

        await CreateTool(UserId).ExecuteAsync(Guid.NewGuid(), "Told the owner.", notified: true, acknowledge: true);

        captured!.Acknowledge.Should().BeTrue();
    }
}
