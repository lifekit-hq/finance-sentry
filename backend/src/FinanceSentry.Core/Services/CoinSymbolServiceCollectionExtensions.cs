namespace FinanceSentry.Core.Services;

using FinanceSentry.Core.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

public static class CoinSymbolServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="ICoinSymbolReader"/>. Each module that keeps a record of coins registers its own
    /// <see cref="ICoinSymbolSource"/> with <c>TryAddEnumerable</c>, so a source registered twice is still read once.
    /// </summary>
    public static IServiceCollection AddCoinSymbols(this IServiceCollection services)
    {
        services.TryAddScoped<ICoinSymbolReader, CoinSymbolReader>();
        return services;
    }
}
