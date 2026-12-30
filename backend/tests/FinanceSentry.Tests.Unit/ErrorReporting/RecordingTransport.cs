namespace FinanceSentry.Tests.Unit.ErrorReporting;

using System.Text.Json;
using Sentry.Extensibility;
using Sentry.Protocol.Envelopes;

/// <summary>The SDK's transport for these tests: it keeps each envelope the SDK would have sent to the tracker.</summary>
internal sealed class RecordingTransport : ITransport
{
    private readonly List<string> _envelopes = [];

    // An envelope is newline-delimited JSON; the event is the line that carries its platform.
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
