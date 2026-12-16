namespace FinanceSentry.Integration;

using FinanceSentry.Core.Services;
using FinanceSentry.Modules.Events.Domain.Ports;
using FinanceSentry.Modules.PortfolioConstruction.Domain.Ports;
using FinanceSentry.Modules.Radar.Domain.Ports;
using FinanceSentry.Modules.Research.Domain.Ports;
using FinanceSentry.Modules.Risk.Domain.Ports;
using Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Wires cross-module and cross-cutting service registrations whose consumers span more than one
/// module. Risk, Research, and Mcp all consume IBookFiguresService; registering it here rather
/// than in any single module prevents an undeclared coupling. See also 039: cross-module read ports.
/// </summary>
public static class CrossModulePortRegistration
{
    public static IServiceCollection AddCrossModulePorts(this IServiceCollection services)
    {
        services.AddBookFigures();

        services.AddScoped<IAllocationPolicySource, IpsAllocationPolicySource>();
        services.AddScoped<IDrawdownPolicySource, IpsDrawdownPolicySource>();
        services.AddScoped<IPositionCapSource, RiskPositionCapSource>();

        // 049: the Events module reads calendars, alerts and the companion outbox through these ports.
        services.AddScoped<IUpcomingCorporateEventReader, EventsCorporateCalendarAdapter>();
        services.AddScoped<IMacroEventReader, EventsMacroEventAdapter>();
        services.AddScoped<IThesisCatalystReader, EventsThesisCatalystAdapter>();
        services.AddScoped<IPeriodicFilingReader, EventsPeriodicFilingAdapter>();
        services.AddScoped<IFiredAlertReader, EventsFiredAlertAdapter>();
        services.AddScoped<IEventDeliveryReader, EventsDeliveryAdapter>();
        services.AddScoped<IEventDeliveryAcknowledger, EventsDeliveryAcknowledgerAdapter>();

        // 412: portfolio value source for book-vs-benchmark change in invested value; bridges Wealth snapshots → Radar.
        services.AddScoped<IPortfolioValueSource, RadarPortfolioValueSource>();
        services.AddScoped<IRiskPictureInputsSource, RadarRiskPictureInputsSource>();
        services.AddScoped<IConcentrationHistorySource, RadarConcentrationHistorySource>();
        // Book income: stored dividend yield and ex-dividend dates bridge Research -> Radar.
        services.AddScoped<IIncomeOutlookSource, RadarIncomeOutlookAdapter>();

        // R1(b): holdings captures (quantity and value per position) bridge Risk's snapshots → Radar's holdings-based return.
        services.AddScoped<IHoldingsHistorySource, RadarHoldingsHistorySource>();

        // 413: portfolio scan data — bridges Research IPS + Risk rules → Radar portfolio scanner.
        services.AddScoped<IPortfolioScanDataReader, PortfolioScanDataReader>();

        // 421: asset dossier — bridges BrokerageSync tax lots and Radar signals → Research dossier query.
        services.AddScoped<IHoldingTaxLotsReader, HoldingTaxLotsAdapter>();
        services.AddScoped<IAssetSignalReader, AssetSignalAdapter>();
        // Asset dossier chart markers and return decomposition — BrokerageSync fills and dividends → Research.
        services.AddScoped<IPositionLedgerSource, PositionLedgerAdapter>();
        // #454 S6: the human-set tax classification of an instrument - BrokerageSync -> Research disposal-tax context.
        services.AddScoped<IInstrumentTaxRegimeSource, InstrumentTaxRegimeAdapter>();
        // #1069: a Hold recommendation answers a fired event - Companion outbox → Research.
        services.AddScoped<IFiredEventSource, ResearchFiredEventAdapter>();
        // 414: thesis track record — bridges Research → Radar's weekly performance brief.
        services.AddScoped<ITrackRecordSource, ResearchTrackRecordSource>();
        // #986: Ledger scoreboard headline — bridges Research → Radar's weekly performance brief.
        services.AddScoped<ILedgerScoreboardSource, ResearchLedgerScoreboardSource>();

        // 726: Portfolio Construction reads scorecards, the IPS and risk limits, and holdings through these ports.
        services.AddScoped<IUniverseScorecardSource, ResearchUniverseScorecardAdapter>();
        services.AddScoped<IConstructionPolicySource, ConstructionPolicyAdapter>();
        services.AddScoped<IHeldEquitySource, BrokerageHeldEquityAdapter>();
        return services;
    }
}
