namespace FinanceSentry.Modules.Wealth.Application.Services;

using FinanceSentry.Core.Connections;

/// <summary>
/// The connection-health labels of one wealth summary (slice S5): for a provider in
/// <see cref="ConnectionHealthOptions.ActiveProviders"/>, what <see cref="ConnectionHealthSurface"/> makes of the health
/// its module stores; for any other provider nothing - bar an account its module holds Dormant - so its rows keep the status their sync path gave them. Read once
/// per summary through every module's <see cref="IConnectionHealthReader"/>; with no provider listed nothing is read.
/// </summary>
internal sealed class ConnectionHealthLabels
{
    /// <summary>No labels: every provider keeps its own status.</summary>
    public static readonly ConnectionHealthLabels None = new([], new ConnectionHealthOptions());

    private readonly ConnectionHealthOptions _options;
    private readonly Dictionary<Guid, ConnectionHealthEntry> _connections;
    private readonly Dictionary<Guid, ConnectionHealthEntry> _accounts;

    private ConnectionHealthLabels(IReadOnlyList<ConnectionHealthEntry> entries, ConnectionHealthOptions options)
    {
        _options = options;
        var active = entries.Where(e => options.IsActive(e.Provider)).ToList();
        _connections = active.Where(e => !e.IsAccount).ToDictionary(e => e.Id);
        // A shadow provider keeps only an account the policy holds Dormant (closed at the bank): that one is quiet, so it
        // must not fail its working siblings' institution.
        _accounts = entries
            .Where(e => e.IsAccount && (options.IsActive(e.Provider) || e.Health.State == ConnectionHealthState.Dormant))
            .ToDictionary(e => e.Id);
    }

    /// <summary>
    /// Reads every module's stored health for <paramref name="userId"/>, or <see cref="None"/> when no provider is
    /// listed or a module cannot be read (best-effort: a label never fails the summary).
    /// </summary>
    public static async Task<ConnectionHealthLabels> ReadAsync(
        IEnumerable<IConnectionHealthReader> readers, ConnectionHealthOptions options, Guid userId, CancellationToken ct)
    {
        if (options.ActiveProviders.Count == 0)
            return None;

        try
        {
            var entries = new List<ConnectionHealthEntry>();
            foreach (var reader in readers)
                entries.AddRange(await reader.GetForUserAsync(userId, ct));

            return new ConnectionHealthLabels(entries, options);
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            return None;
        }
    }

    /// <summary>Whether <paramref name="provider"/>'s rows are labelled from its health.</summary>
    public bool IsActive(string provider) => _options.IsActive(provider);

    /// <summary>
    /// A bank account's label (<see cref="ConnectionHealthSurface.Effective"/>: its connection's state while the person is
    /// told about it, else its own), or null to keep the sync's status.
    /// </summary>
    public string? ForAccount(Guid accountId, string provider, Guid? connectionId)
    {
        var account = _accounts.TryGetValue(accountId, out var own) ? own.Health.State : (ConnectionHealthState?)null;
        if (!IsActive(provider))
            return account == ConnectionHealthState.Dormant ? ConnectionHealthSurface.Dormant : null;

        var connection = connectionId is { } id && _connections.TryGetValue(id, out var shared)
            ? shared.Health.State
            : (ConnectionHealthState?)null;

        return ConnectionHealthSurface.StatusFor(provider, ConnectionHealthSurface.Effective(connection, account), _options);
    }

    /// <summary>
    /// A provider-level institution's label (a crypto venue, a broker): the most urgent state of the institution's own
    /// connections, or null to keep the status the holdings give it. A side feed (<c>ibkr-flex</c>, a daily statement
    /// beside the live feed) labels the institution only when no own connection is listed - a Flex-only account has
    /// nothing else to go by; beside a live feed its trouble is shown on its own line (<see cref="SideFeedsFor"/>),
    /// because the live feed's fresh holdings are what the balance is read from.
    /// </summary>
    public string? ForInstitution(string provider)
    {
        var own = ConnectionsOf(provider).Where(e => !IsSideFeed(e, provider)).Select(e => e.Health.State).ToList();
        var states = own.Count > 0 ? own : ConnectionsOf(provider).Select(e => e.Health.State).ToList();

        return ConnectionHealthSurface.Worst(states) is { } state ? ConnectionHealthSurface.StatusFor(state) : null;
    }

    /// <summary>
    /// The side feeds of <paramref name="provider"/>'s institution that carry a label of their own, each named in words,
    /// when the institution also has an own connection; empty otherwise (a side feed alone already labels the institution).
    /// </summary>
    public IReadOnlyList<SideFeedLabel> SideFeedsFor(string provider)
    {
        var connections = ConnectionsOf(provider).ToList();
        if (!connections.Any(e => !IsSideFeed(e, provider)))
            return [];

        return [.. connections
            .Where(e => IsSideFeed(e, provider))
            .Select(e => (Entry: e, Label: ConnectionHealthSurface.StatusFor(e.Health.State)))
            .Where(x => x.Label is not null)
            .Select(x => new SideFeedLabel(x.Entry.Provider, ConnectionHealthSurface.FeedName(x.Entry.Provider), x.Label!))];
    }

    private IEnumerable<ConnectionHealthEntry> ConnectionsOf(string provider)
        => _connections.Values.Where(e =>
            string.Equals(ConnectionHealthSurface.InstitutionOf(e.Provider), provider, StringComparison.OrdinalIgnoreCase));

    private static bool IsSideFeed(ConnectionHealthEntry entry, string institution)
        => !string.Equals(entry.Provider, institution, StringComparison.OrdinalIgnoreCase);
}

/// <summary>A side feed's own line on its institution: the feed in words and its health label.</summary>
internal sealed record SideFeedLabel(string Provider, string Name, string Status);
