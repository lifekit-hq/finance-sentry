namespace FinanceSentry.Core.Connections;

/// <summary>
/// The connection-health state machine (report §6–§7). Pure: it reads the current health and one attempt,
/// and returns the next health and the outcome, which fires only on the transition that earns it.
/// <list type="bullet">
/// <item>One success makes any state Healthy; it resolves only a state the user was told about.</item>
/// <item>One failed request is never told, whatever it said: a credential failure is confirmed only when a later attempt
/// fails on the credential too (<see cref="IsConfirmedCredentialLoss"/>). A definitive one is confirmed by any credential
/// failure at least <see cref="ProbeMinSpacing"/> later (a probe, an early re-check or the next run); a suspect one by a
/// suspect one seen again after <see cref="ConnectionHealthOptions.SuspectConfirmationWindow"/>, or by a probe that fails
/// on the credential. Confirmation makes any state ActionRequired, which holds until a success; until then the
/// connection is Degraded (silent) and keeps syncing.</item>
/// <item>Any other counted failure makes Healthy Degraded (silent); Failing once there are
/// <see cref="ConnectionHealthOptions.FailingMinConsecutiveFailures"/> failures and
/// <see cref="ConnectionHealthOptions.FailingMinTimeWithoutSuccess"/> without a success; Dormant once the streak
/// has lasted <see cref="ConnectionHealthOptions.DormantAfter"/>.</item>
/// <item>A rate-limited answer counts like a transient one, is never a credential signal, and may carry the time
/// before which no scheduled run calls the provider (<see cref="ConnectionHealth.NotBefore"/>).</item>
/// <item>A not-ready answer is not counted while the last success is younger than the source's
/// <see cref="ConnectionHealthSourceOptions.NotReadyDeadline"/> (a connection that never succeeded is aged from when it was
/// connected); past it, it counts like a transient failure.</item>
/// <item>An internal failure is ours, not the provider's: it leaves the health as it was.</item>
/// <item>A scheduled run skips an ActionRequired connection (<see cref="ScheduledRunPausedUntil"/>), except for one
/// probe per <see cref="ConnectionHealthOptions.ActionRequiredProbeInterval"/>; a success clears the state as usual.
/// An active provider's Dormant connection is slowed the same way, to one run per
/// <see cref="ConnectionHealthOptions.DormantSyncInterval"/> (<see cref="DormantPausedUntil"/>).</item>
/// <item>An unconfirmed credential failure, or a Dormant connection, is probed (<see cref="ProbeDue"/>): a cheap authenticated
/// call per provider, at most one per connection per <see cref="ConnectionHealthOptions.ProbeInterval"/>. A failed probe
/// that is a credential failure confirms the suspicion (<see cref="RecordProbeFailure"/>); a successful one clears it
/// but never heals a Dormant connection (<see cref="RecordProbeSuccess"/>).</item>
/// </list>
/// </summary>
public static class ConnectionHealthPolicy
{
    /// <summary>
    /// How early a probe may start. A daily cron run starts about when the previous one did, a few seconds before
    /// that run's failure was stamped; without the slack a once-a-day source would skip its probe every other day.
    /// </summary>
    private static readonly TimeSpan ProbeSlack = TimeSpan.FromMinutes(5);

    /// <summary>
    /// The least time between a failed attempt and the probe that follows it: Monobank's personal API answers one call a
    /// minute per token, and no provider is helped by a second call within the minute.
    /// </summary>
    public static readonly TimeSpan ProbeMinSpacing = TimeSpan.FromMinutes(1);

    public static ConnectionHealthEvaluation RecordSuccess(ConnectionHealth current, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(current);

        var next = current with
        {
            State = ConnectionHealthState.Healthy,
            ConsecutiveFailures = 0,
            FirstFailureAt = null,
            LastSuccessAt = at,
            SuspectSince = null,
            StateChangedAt = current.State == ConnectionHealthState.Healthy ? current.StateChangedAt : at,
            NotBefore = null,
        };

        var userWasTold = current.State is ConnectionHealthState.Failing
            or ConnectionHealthState.ActionRequired
            or ConnectionHealthState.Dormant;

        return new ConnectionHealthEvaluation(current, next, userWasTold ? ConnectionHealthOutcome.Resolve : ConnectionHealthOutcome.None);
    }

    /// <param name="source">
    /// The failing source's own values; null reads as the defaults (a not-ready answer has no grace).
    /// </param>
    /// <param name="connectedAt">
    /// When the connection was made; ages a not-ready answer on a connection that has not succeeded yet.
    /// </param>
    public static ConnectionHealthEvaluation RecordFailure(
        ConnectionHealth current,
        ProviderFailure failure,
        DateTimeOffset at,
        ConnectionHealthOptions options,
        ConnectionHealthSourceOptions? source = null,
        DateTimeOffset? connectedAt = null)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(failure);
        ArgumentNullException.ThrowIfNull(options);

        if (failure.Class == FailureClass.Internal)
            return new ConnectionHealthEvaluation(current, current, ConnectionHealthOutcome.None);

        var counted = current with
        {
            ConsecutiveFailures = current.ConsecutiveFailures + 1,
            FirstFailureAt = current.FirstFailureAt ?? at,
            LastFailureAt = at,
            LastFailureClass = failure.Class,
            LastFailureCode = Truncate(failure.Code),
            NotBefore = LaterOf(current.NotBefore is { } held && held > at ? held : null, failure.NotBefore),
        };

        if (current.State == ConnectionHealthState.ActionRequired)
            return new ConnectionHealthEvaluation(current, counted, ConnectionHealthOutcome.None);

        if (failure.Class == FailureClass.NotReady && IsWithinNotReadyGrace(current, at, source, connectedAt))
            return new ConnectionHealthEvaluation(current, current, ConnectionHealthOutcome.None);

        if (failure.Class == FailureClass.Credential)
        {
            if (IsConfirmedCredentialLoss(current, failure, at, options))
            {
                return new ConnectionHealthEvaluation(
                    current,
                    MoveTo(counted with { SuspectSince = null }, ConnectionHealthState.ActionRequired, at),
                    ConnectionHealthOutcome.NotifyActionRequired);
            }

            counted = counted with { SuspectSince = current.SuspectSince ?? at };
        }

        return Progress(current, counted, at, options);
    }

    /// <summary>
    /// When a scheduled run may next call the provider, or null when it may go ahead now. Two things pause it, and
    /// the later wins:
    /// <list type="bullet">
    /// <item>The provider named a time (<see cref="ConnectionHealth.NotBefore"/>, a rate limit's <c>Retry-After</c>)
    /// that has not come.</item>
    /// <item>The connection is ActionRequired and its probe is not due. The probe is timed from
    /// <see cref="ConnectionHealth.LastFailureAt"/>, which a failed probe renews, so no field is added; a
    /// connection with no failure on record has nothing to time from and is probed at once. A probe may start
    /// <see cref="ProbeSlack"/> early.</item>
    /// </list>
    /// With <paramref name="slowDormant"/> (the provider is in <see cref="ConnectionHealthOptions.ActiveProviders"/>), a
    /// Dormant connection is paused too (<see cref="DormantPausedUntil"/>). A run the person triggers does not ask: it
    /// always goes ahead.
    /// </summary>
    public static DateTimeOffset? ScheduledRunPausedUntil(
        ConnectionHealth health, DateTimeOffset now, ConnectionHealthOptions options, bool slowDormant = false)
    {
        ArgumentNullException.ThrowIfNull(health);
        ArgumentNullException.ThrowIfNull(options);

        var notBefore = NotBeforePausedUntil(health, now);
        var probeAt = health.State == ConnectionHealthState.ActionRequired
            ? NextRunAt(health, now, options.ActionRequiredProbeInterval)
            : null;
        var dormant = slowDormant ? DormantPausedUntil(health, now, options) : null;

        return LaterOf(LaterOf(notBefore, probeAt), dormant);
    }

    /// <summary>
    /// When a Dormant connection's slowed cadence next lets a scheduled run try it, or null when it may go ahead now
    /// (or is not Dormant): one run per <see cref="ConnectionHealthOptions.DormantSyncInterval"/>, timed from
    /// <see cref="ConnectionHealth.LastFailureAt"/> as the ActionRequired probe is, so a failed run renews the pause and a
    /// reconnect that clears the last failure lets the next run through. A success leaves Dormant, so the cadence is
    /// back at once. Whether it applies is the caller's: only to a provider in
    /// <see cref="ConnectionHealthOptions.ActiveProviders"/>.
    /// </summary>
    public static DateTimeOffset? DormantPausedUntil(ConnectionHealth health, DateTimeOffset now, ConnectionHealthOptions options)
    {
        ArgumentNullException.ThrowIfNull(health);
        ArgumentNullException.ThrowIfNull(options);

        return health.State == ConnectionHealthState.Dormant
            ? NextRunAt(health, now, options.DormantSyncInterval)
            : null;
    }

    /// <summary>
    /// A failed probe (<see cref="ProbeDue"/>): recorded as any failed attempt, except that a credential failure on a
    /// connection already suspect confirms it at once - the report's "once plus a failed probe" - whatever its own
    /// strength, so the connection becomes ActionRequired without waiting out
    /// <see cref="ConnectionHealthOptions.SuspectConfirmationWindow"/>. Any other failure (an outage, a rate limit) confirms
    /// nothing and is counted as usual.
    /// </summary>
    public static ConnectionHealthEvaluation RecordProbeFailure(
        ConnectionHealth current,
        ProviderFailure failure,
        DateTimeOffset at,
        ConnectionHealthOptions options,
        ConnectionHealthSourceOptions? source = null,
        DateTimeOffset? connectedAt = null)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(failure);

        var confirms = failure.Class == FailureClass.Credential && current.SuspectSince is not null;
        return RecordFailure(
            current, confirms ? failure with { Strength = FailureStrength.Definitive } : failure, at, options, source, connectedAt);
    }

    /// <summary>
    /// A successful probe (<see cref="ProbeDue"/>): as any success, except on a Dormant connection. A probe proves the
    /// credential works, not that the resource whose failure made the connection Dormant is back, so it only clears
    /// the suspicion there; the state, the failure streak and the last failure that times the slowed cadence stay, and
    /// only a success of the slowed sync itself (<see cref="RecordSuccess"/>) heals it and resolves the alert.
    /// </summary>
    public static ConnectionHealthEvaluation RecordProbeSuccess(ConnectionHealth current, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(current);

        return current.State == ConnectionHealthState.Dormant
            ? new ConnectionHealthEvaluation(current, current with { SuspectSince = null }, ConnectionHealthOutcome.None)
            : RecordSuccess(current, at);
    }

    /// <summary>
    /// Why the probe job should probe this connection now, or null when it should leave it alone. At most one probe per
    /// connection per <see cref="ConnectionHealthOptions.ProbeInterval"/>, and none for a connection that is neither
    /// suspect nor Dormant:
    /// <list type="bullet">
    /// <item><see cref="ConnectionHealthProbeReason.Suspect"/>: a credential failure stands unconfirmed. The first
    /// probe may follow the failure that raised it after <see cref="ProbeMinSpacing"/>; once another failed attempt came
    /// after it (a probe that failed for some other reason, or a scheduled run), not before a probe window has passed since
    /// that attempt.</item>
    /// <item><see cref="ConnectionHealthProbeReason.Dormant"/>: the connection is Dormant and its slowed cadence is due
    /// (<see cref="DormantPausedUntil"/>), timed from the last failure as the slowed sync is, so whichever of the two
    /// calls first renews the pause for the other.</item>
    /// </list>
    /// Never while the provider's <see cref="ConnectionHealth.NotBefore"/> has not come, and never for an ActionRequired
    /// connection, whose scheduled run already probes it daily (<see cref="ScheduledRunPausedUntil"/>). Whether the probe
    /// is made is the caller's: only for a provider in <see cref="ConnectionHealthOptions.ActiveProviders"/>.
    /// </summary>
    public static ConnectionHealthProbeReason? ProbeDue(ConnectionHealth health, DateTimeOffset now, ConnectionHealthOptions options)
    {
        ArgumentNullException.ThrowIfNull(health);
        ArgumentNullException.ThrowIfNull(options);

        if (NotBeforePausedUntil(health, now) is not null)
            return null;

        switch (health.State)
        {
            case ConnectionHealthState.ActionRequired:
                return null;
            case ConnectionHealthState.Dormant:
                return DormantPausedUntil(health, now, options) is null ? ConnectionHealthProbeReason.Dormant : null;
        }

        if (health.SuspectSince is not { } since)
            return null;

        var lastAttempt = health.LastFailureAt ?? since;
        var wait = lastAttempt <= since ? ProbeMinSpacing : options.ProbeInterval - ProbeSlack;
        return now - lastAttempt >= wait ? ConnectionHealthProbeReason.Suspect : null;
    }

    /// <summary>
    /// The time the provider asked scheduled runs to wait for (<see cref="ConnectionHealth.NotBefore"/>), or null
    /// when it has passed or none was named. For a scheduler that parks an unusable credential its own way and so
    /// asks only about this.
    /// </summary>
    public static DateTimeOffset? NotBeforePausedUntil(ConnectionHealth health, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(health);
        return health.NotBefore is { } named && now < named ? named : null;
    }

    /// <summary>
    /// Failures in a row, this one included, before a failure other than a credential refusal is confirmed: one failed
    /// request is never told, the next one that fails too may be.
    /// </summary>
    public const int ConfirmingFailures = 2;

    /// <summary>
    /// Whether <paramref name="failure"/> is one the policy has not confirmed, read from the health the attempt left
    /// (<paramref name="after"/>): nobody is told about it, nothing is parked on it and nothing shows it as an error, by the
    /// policy or by a provider's own handling in shadow mode. A credential refusal stays unconfirmed until a later attempt
    /// is refused too and the health reads ActionRequired; any other failure until a later attempt fails too
    /// (<see cref="ConfirmingFailures"/>). An attempt whose health could not be recorded (null) confirms nothing either,
    /// and neither does a failure the health does not count (an internal one), unless counted failures came before it.
    /// </summary>
    public static bool IsUnconfirmedFailure(ProviderFailure failure, ConnectionHealth? after)
    {
        ArgumentNullException.ThrowIfNull(failure);
        return IsUnconfirmed(failure.Class, after);
    }

    /// <summary>
    /// Whether the failure <paramref name="health"/> last recorded is still unconfirmed (<see cref="IsUnconfirmedFailure"/>),
    /// for a reader that has only the stored health. False when it records no failure since the last success.
    /// </summary>
    public static bool HoldsUnconfirmedFailure(ConnectionHealth health)
    {
        ArgumentNullException.ThrowIfNull(health);
        return health is { ConsecutiveFailures: > 0, LastFailureClass: { } last } && IsUnconfirmed(last, health);
    }

    private static bool IsUnconfirmed(FailureClass failureClass, ConnectionHealth? after) =>
        after?.State != ConnectionHealthState.ActionRequired
        && (failureClass == FailureClass.Credential || after is not { ConsecutiveFailures: >= ConfirmingFailures });

    /// <summary>
    /// Whether this credential failure confirms the loss: only a standing suspicion from an earlier attempt can be
    /// confirmed, so the first refusal never is. A definitive refusal confirms it once the suspicion is at least
    /// <see cref="ProbeMinSpacing"/> old: an answer inside the minute is the same moment asked twice, not a second attempt.
    /// A suspect one needs <see cref="ConnectionHealthOptions.SuspectConfirmationWindow"/>, unless a failed probe made it
    /// definitive (<see cref="RecordProbeFailure"/>).
    /// </summary>
    private static bool IsConfirmedCredentialLoss(
        ConnectionHealth current, ProviderFailure failure, DateTimeOffset at, ConnectionHealthOptions options) =>
        current.SuspectSince is { } since
        && at - since >= (failure.Strength == FailureStrength.Definitive ? ProbeMinSpacing : options.SuspectConfirmationWindow);

    /// <summary>
    /// A not-ready answer is the provider still preparing what we asked for. It is not counted while the last
    /// success (or, before the first one, the connection) is younger than the source's deadline; a source with no
    /// deadline has no grace, and a connection with neither a success nor a start time has no age to excuse it,
    /// so both count.
    /// </summary>
    private static bool IsWithinNotReadyGrace(
        ConnectionHealth current, DateTimeOffset at, ConnectionHealthSourceOptions? source, DateTimeOffset? connectedAt) =>
        source?.NotReadyDeadline is { } deadline
        && (current.LastSuccessAt ?? connectedAt) is { } since
        && at - since < deadline;

    // The next run of a paused connection, timed from its last failure; null when it is due (it may start ProbeSlack
    // early) or there is no failure on record to time from.
    private static DateTimeOffset? NextRunAt(ConnectionHealth health, DateTimeOffset now, TimeSpan interval)
    {
        if (health.LastFailureAt is not { } lastFailureAt)
            return null;

        var nextRunAt = lastFailureAt + interval;
        return now < nextRunAt - ProbeSlack ? nextRunAt : null;
    }

    private static DateTimeOffset? LaterOf(DateTimeOffset? a, DateTimeOffset? b) =>
        a is null ? b : b is null ? a : a >= b ? a : b;

    private static ConnectionHealthEvaluation Progress(
        ConnectionHealth current, ConnectionHealth counted, DateTimeOffset at, ConnectionHealthOptions options)
    {
        if (current.State == ConnectionHealthState.Dormant)
            return new ConnectionHealthEvaluation(current, counted, ConnectionHealthOutcome.None);

        if (at - counted.FirstFailureAt >= options.DormantAfter)
        {
            return new ConnectionHealthEvaluation(
                current, MoveTo(counted, ConnectionHealthState.Dormant, at), ConnectionHealthOutcome.GoDormant);
        }

        if (current.State == ConnectionHealthState.Failing)
            return new ConnectionHealthEvaluation(current, counted, ConnectionHealthOutcome.None);

        // "At least 2 h without success": from the last success, or from the first failure when there was none.
        var withoutSuccessSince = counted.LastSuccessAt ?? counted.FirstFailureAt;
        if (counted.ConsecutiveFailures >= options.FailingMinConsecutiveFailures
            && at - withoutSuccessSince >= options.FailingMinTimeWithoutSuccess)
        {
            return new ConnectionHealthEvaluation(
                current, MoveTo(counted, ConnectionHealthState.Failing, at), ConnectionHealthOutcome.NotifyFailing);
        }

        return new ConnectionHealthEvaluation(
            current, MoveTo(counted, ConnectionHealthState.Degraded, at), ConnectionHealthOutcome.None);
    }

    private static ConnectionHealth MoveTo(ConnectionHealth health, ConnectionHealthState state, DateTimeOffset at) =>
        health.State == state ? health : health with { State = state, StateChangedAt = at };

    private static string? Truncate(string? code) =>
        code is { Length: > ConnectionHealth.FailureCodeMaxLength } ? code[..ConnectionHealth.FailureCodeMaxLength] : code;
}
