namespace FinanceSentry.Modules.Research.Domain.Scoring;

/// <summary>Where the price sits against fair value.</summary>
public enum PriceTagClass
{
    Cheap,
    Fair,
    Rich,
    Unread,
}

/// <summary>Which readings the price tag rests on (<see cref="PriceTagReading.Basis"/>).</summary>
public static class PriceTagBases
{
    public const string DcfAndPeers = "dcf_and_peers";
    public const string DcfOnly = "dcf_only";
    public const string PeersOnly = "peers_only";
    public const string OwnHistory = "own_history";
    public const string None = "none";
}

/// <summary>
/// The price tag: today's price against a fair-value range. <see cref="FairLow"/> and <see cref="FairHigh"/> are in the
/// quote currency's major unit; null on the own-history fallback, where only the premium is read.
/// <see cref="DcfReason"/>, <see cref="DcfDetail"/> and <see cref="PeerReason"/> are the models' own reasons for a missing
/// figure; they change no class and no figure.
/// <see cref="TurnsBuyBelow"/> is the price below which a Rich share reads Fair, so a WAIT can name the price at which it
/// turns BUY.
/// </summary>
public sealed record PriceTagReading(
    PriceTagClass Class,
    string Basis,
    decimal? Price,
    decimal? FairLow,
    decimal? FairHigh,
    decimal? DcfLow,
    decimal? DcfHigh,
    decimal? PeerValue,
    decimal? OwnHistoryPremiumPct,
    decimal? TurnsBuyBelow,
    string? Currency,
    string Reason,
    string? DcfReason = null,
    string? DcfDetail = null,
    string? PeerReason = null);

/// <summary>What the price tag reads. A model that could not be evaluated leaves its figures null.</summary>
public sealed record PriceTagInputs(
    decimal? Price,
    bool PriceStale,
    string? Currency,
    decimal? DcfLow,
    decimal? DcfHigh,
    string? DcfCurrency,
    decimal? PeerValue,
    string? PeerCurrency,
    decimal? OwnHistoryPremiumPct,
    string? DcfReason = null,
    string? DcfDetail = null,
    string? PeerReason = null);

/// <summary>How the trend reads as a timing note (<see cref="TimingReading.Note"/>). It never decides the word.</summary>
public static class TimingNotes
{
    public const string Falling = "falling";
    public const string Stretched = "stretched";
    public const string Steady = "steady";
    public const string Unread = "unread";
}

/// <summary>The trend as a timing note: today's regime-adjusted structure score and crowding class, unchanged from earlier rules.</summary>
public sealed record TimingReading(int? Score, string? Crowding, string Note, string Reason);
