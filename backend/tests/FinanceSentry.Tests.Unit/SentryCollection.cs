namespace FinanceSentry.Tests.Unit;

using Xunit;

/// <summary>Tests that start the SDK share its one static hub, so they run one after another.</summary>
[CollectionDefinition(Name)]
public sealed class SentryCollection
{
    public const string Name = "Sentry SDK";
}
