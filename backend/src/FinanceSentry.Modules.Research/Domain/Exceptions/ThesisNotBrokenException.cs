namespace FinanceSentry.Modules.Research.Domain.Exceptions;

using FinanceSentry.Core.Exceptions;

/// <summary>An owner ruling on a thesis break, for a thesis that has no break to rule on.</summary>
public class ThesisNotBrokenException()
    : ApiException(409, "THESIS_NOT_BROKEN", "The thesis has no break to dismiss.");
