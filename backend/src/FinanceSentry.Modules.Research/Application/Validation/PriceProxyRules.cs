namespace FinanceSentry.Modules.Research.Application.Validation;

using FinanceSentry.Modules.Research.Domain;
using FinanceSentry.Modules.Research.Domain.Exceptions;

/// <summary>
/// A thesis's price stand-in (<see cref="InvestmentThesis.PriceProxyTicker"/>) is one symbol, kept the way a ticker
/// is: trimmed, upper-case and at most <see cref="MaxLength"/> characters, the width of the ticker column. A blank
/// stand-in, or one naming the thesis's own ticker, means the ticker is priced as itself and is stored as none. A
/// value that cannot be a symbol is refused rather than cut, since a shortened symbol quotes another security.
/// </summary>
public static class PriceProxyRules
{
    public const int MaxLength = 20;

    public static string? Normalize(string proxy, string ticker)
    {
        var symbol = proxy.Trim().ToUpperInvariant();
        if (symbol.Length == 0 || symbol == ticker)
        {
            return null;
        }

        if (symbol.Length > MaxLength || symbol.Any(char.IsWhiteSpace))
        {
            throw new InvalidPriceProxyException(
                $"A price stand-in is one symbol of at most {MaxLength} characters with no spaces; got '{symbol}'.");
        }

        return symbol;
    }
}
