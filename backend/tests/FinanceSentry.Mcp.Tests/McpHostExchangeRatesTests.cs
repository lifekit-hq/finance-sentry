using FinanceSentry.Core.Utils;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace FinanceSentry.Mcp.Tests;

/// <summary>
/// The MCP host runs no Hangfire server, so the API's scheduled rate refresh never reached it: its table stayed the USD,
/// EUR, GBP and UAH seed, and get_dcf_valuation answered EQUITY_BRIDGE_UNAVAILABLE with FX_UNKNOWN for CNQ, which reports
/// in CAD and is quoted in USD.
/// </summary>
public sealed class McpHostExchangeRatesTests : IDisposable
{
    public McpHostExchangeRatesTests() => CurrencyConverter.ResetToSeed();

    public void Dispose() => CurrencyConverter.ResetToSeed();

    [Fact]
    public async Task OnceStarted_TheMcpHostConvertsCadAtTheFeedsRate()
    {
        using var host = BuildMcpHost();

        await host.StartAsync();
        var cad = CurrencyConverter.Convert(1m, "CAD");
        await host.StopAsync();

        cad.Should().Be(
            new ConvertResult(1m / 1.434995m, FxStatus.Exact),
            "the recorded feed quotes 1.434995 Canadian dollars to the US dollar");
    }

    /// <summary>The graph both transports share, with the configuration production gives the MCP host.</summary>
    private static IHost BuildMcpHost()
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            EnvironmentName = Environments.Production,
            DisableDefaults = true,
        });
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Default"] = "Host=127.0.0.1;Port=1;Database=x;Username=x;Password=x;Timeout=1",
            ["Deduplication:MasterKeyBase64"] = "MDEyMzQ1Njc4OUFCQ0RFRg==",
        });

        McpServiceRegistration.RegisterShared(builder.Services, builder.Configuration);
        RecordedExchangeRateFeed.ServeTo(builder.Services);
        return builder.Build();
    }
}
