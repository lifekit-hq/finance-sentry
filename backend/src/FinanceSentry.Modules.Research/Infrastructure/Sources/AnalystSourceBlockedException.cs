namespace FinanceSentry.Modules.Research.Infrastructure.Sources;

/// <summary>
/// Thrown when an analyst-actions source refuses this server outright (403 Forbidden, such as a bot challenge
/// in front of the page). No retry gets past it, so the job treats it as a known state of the source, not as a
/// fault in this code. The message carries the source and the status only, never the page's body.
/// </summary>
public sealed class AnalystSourceBlockedException(string message) : Exception(message);
