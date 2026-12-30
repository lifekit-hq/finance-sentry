namespace FinanceSentry.Infrastructure.Connections;

using FinanceSentry.Core.Connections;
using Microsoft.Extensions.Logging;

/// <summary>
/// The level a scheduled sync logs one failed attempt at, from the classifier's reading of it. The error tracker reports
/// every line at Error and above, so a failure that clears on its own (<see cref="FailureClassExtensions.IsTransientLike"/>:
/// a provider outage, a throttle, a statement not ready yet) is a Warning: the connection-health policy counts it, and
/// once it persists the policy raises the alert and the tracker report itself (<see cref="ISyncFailureReporter"/>). Any
/// other failure stays an Error, so one in our own code reaches the tracker at once.
/// </summary>
public static class SyncFailureLogLevel
{
    public static LogLevel Of(ProviderFailure failure) =>
        failure.Class.IsTransientLike() ? LogLevel.Warning : LogLevel.Error;
}
