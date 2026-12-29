namespace FinanceSentry.Tests.Unit.Alerts;

using System.Text.Json;
using FinanceSentry.Infrastructure.ErrorReporting;
using FinanceSentry.Modules.Alerts.Domain.Ports;
using FinanceSentry.Modules.Alerts.Infrastructure.ErrorTracker;
using FluentAssertions;
using Sentry;
using Sentry.Extensibility;
using Sentry.Protocol.Envelopes;
using Xunit;

/// <summary>
/// The move off GitHub issues (#1630 to the shared tracker): a sync failure reaches the tracker as one error event whose
/// fingerprint is the dedupe key, with the error class, account kind and streak, and the host's scrubber still applies. The
/// real SDK runs in its own hub against a transport that keeps what would be sent, so nothing leaves the process.
/// </summary>
[Collection(SentryCollection.Name)]
public sealed class SentrySyncFailureIssueTrackerTests : IDisposable
{
    private readonly RecordingTransport _transport = new();
    private readonly IDisposable _sdk;
    private readonly IHub _hub = HubAdapter.Instance;

    public SentrySyncFailureIssueTrackerTests()
    {
        _sdk = SentrySdk.Init(options =>
        {
            options.Dsn = "http://0123456789abcdef0123456789abcdef@bugsink.invalid:8000/1";
            ErrorTracker.Apply(options, "finance-sentry-api");
            options.Transport = _transport;
            options.AutoSessionTracking = false;
        });
    }

    public void Dispose() => _sdk.Dispose();

    private static TrackerEvent Failing(string code) => new(
        "sync-failure:binance:ExchangeCredential:0b9f6a3e-aaaa-4222-8333-944455556666:Transient",
        "Sync failing: binance ExchangeCredential 0b9f6a3e (Transient)",
        new Dictionary<string, string>
        {
            ["provider"] = "binance", ["account_kind"] = "ExchangeCredential", ["error_class"] = "Transient", ["error_code"] = code,
        },
        new Dictionary<string, string> { ["streak_current_days"] = "2" });

    [Fact]
    public async Task AFailure_IsOneErrorEvent_GroupedByItsFingerprint_WithKindClassAndStreak()
    {
        var tracker = new SentrySyncFailureIssueTracker(_hub);
        tracker.Capture(Failing("HTTP_503"));
        tracker.Capture(Failing("HTTP_503"));
        await SentrySdk.FlushAsync(TimeSpan.FromSeconds(5));

        var events = _transport.Events();
        events.Should().HaveCount(2);
        var root = events[0].RootElement;
        root.GetProperty("fingerprint").EnumerateArray().Select(f => f.GetString()).Should().Equal(
            "sync-failure:binance:ExchangeCredential:0b9f6a3e-aaaa-4222-8333-944455556666:Transient");
        root.GetProperty("level").GetString().Should().Be("error");
        var tags = root.GetProperty("tags");
        tags.GetProperty("account_kind").GetString().Should().Be("ExchangeCredential");
        tags.GetProperty("error_class").GetString().Should().Be("Transient");
        root.GetProperty("extra").GetProperty("streak_current_days").GetString().Should().Be("2");
        events[1].RootElement.GetProperty("fingerprint").GetRawText().Should().Be(root.GetProperty("fingerprint").GetRawText());
    }

    [Fact]
    public async Task ALongNumberInAField_IsRemovedByTheHostsScrubber()
    {
        new SentrySyncFailureIssueTracker(_hub).Capture(Failing("26007233566001"));
        await SentrySdk.FlushAsync(TimeSpan.FromSeconds(5));

        _transport.Events().Should().ContainSingle().Subject.RootElement.GetRawText().Should().NotContain("26007233566001");
    }

    [Fact]
    public void WithoutADsn_TheTrackerIsOff_AndCaptureSendsNothing()
    {
        _sdk.Dispose();
        using var off = SentrySdk.Init(options =>
        {
            options.Dsn = string.Empty;
            options.Transport = _transport;
        });
        var tracker = new SentrySyncFailureIssueTracker(HubAdapter.Instance);

        tracker.IsEnabled.Should().BeFalse();
        tracker.Capture(Failing("HTTP_503"));

        _transport.Events().Should().BeEmpty();
    }

    private sealed class RecordingTransport : ITransport
    {
        private readonly List<string> _envelopes = [];

        public IReadOnlyList<JsonDocument> Events()
        {
            lock (_envelopes)
            {
                return _envelopes
                    .SelectMany(envelope => envelope.Split('\n'))
                    .Where(line => line.StartsWith("{\"", StringComparison.Ordinal) && line.Contains("\"platform\"", StringComparison.Ordinal))
                    .Select(line => JsonDocument.Parse(line))
                    .ToList();
            }
        }

        public async Task SendEnvelopeAsync(Envelope envelope, CancellationToken cancellationToken = default)
        {
            using var stream = new MemoryStream();
            await envelope.SerializeAsync(stream, null, cancellationToken);
            lock (_envelopes)
                _envelopes.Add(System.Text.Encoding.UTF8.GetString(stream.ToArray()));
        }
    }
}
