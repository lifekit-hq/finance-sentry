namespace FinanceSentry.Modules.Research.Domain.Exceptions;

using FinanceSentry.Core.Exceptions;

public class InvalidPriceProxyException(string detail)
    : ApiException(422, "INVALID_PRICE_PROXY", detail);
