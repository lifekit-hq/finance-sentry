namespace FinanceSentry.Core.Connections;

/// <summary>How sure a classification is; decides what confirms it (report §5).</summary>
public enum FailureStrength
{
    /// <summary>
    /// The provider said so plainly. Still one answer: a credential failure at least a minute later confirms it
    /// (<see cref="ConnectionHealthPolicy.RecordFailure"/>).
    /// </summary>
    Definitive,

    /// <summary>
    /// Looks like the class, but the provider sends it for other reasons too: confirmed only when seen again after
    /// <see cref="ConnectionHealthOptions.SuspectConfirmationWindow"/>, or by a failed probe.
    /// </summary>
    Suspect,
}
