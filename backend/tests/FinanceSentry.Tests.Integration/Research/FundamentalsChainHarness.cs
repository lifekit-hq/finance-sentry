namespace FinanceSentry.Tests.Integration.Research;

using System.Collections.Concurrent;
using System.Net;
using System.Text;
using FinanceSentry.Core.Auth;
using FinanceSentry.Core.Interfaces;
using FinanceSentry.Modules.Research;
using FinanceSentry.Modules.Research.Application.Commands;
using FinanceSentry.Modules.Research.Application.Services;
using FinanceSentry.Modules.Research.Application.Services.Fundamentals;
using FinanceSentry.Modules.Research.Domain;
using FinanceSentry.Modules.Research.Domain.Repositories;
using FinanceSentry.Modules.Research.Infrastructure.Persistence;
using FinanceSentry.Modules.Research.Infrastructure.Sources;
using FinanceSentry.Tests.Integration.Shared;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

/// <summary>
/// The fundamentals chain through the module's real registration (<c>AddFundamentalsChain</c>): the real
/// <see cref="SecEdgarService"/>, both EDGAR taxonomy sources, the Yahoo source and the history store, with only the
/// HTTP edge replaced by recorded provider responses. EDGAR answers are the 2026-10-07 recording; Yahoo answers the
/// recording named by the capture suffix (<c>GRAB-fundamentals-timeseries{suffix}.json</c>); anything not recorded
/// answers as the provider does for an unknown tag or symbol.
/// </summary>
internal sealed class FundamentalsChainHarness
{
    /// <summary>The day the EDGAR responses and the first Yahoo responses were recorded.</summary>
    public static readonly DateTimeOffset OctoberCapture = new(2026, 10, 7, 12, 0, 0, TimeSpan.Zero);

    /// <summary>The day the second GRAB Yahoo response was recorded, one quarterly report later.</summary>
    public static readonly DateTimeOffset DecemberCapture = new(2026, 12, 24, 12, 0, 0, TimeSpan.Zero);

    public const string OctoberYahoo = "";
    public const string DecemberYahoo = "-2026-12-24";

    private static readonly string FixtureDir =
        Path.Combine(AppContext.BaseDirectory, "Research", "Fixtures", "Fundamentals");

    // Yahoo's real answer for a symbol it has no fundamentals for: every series present, no points.
    private const string YahooEmptyAnswer =
        """{"timeseries":{"result":[{"meta":{"symbol":["NOSUCHTKR"],"type":["annualTotalRevenue"]}}],"error":null}}""";

    public ConcurrentBag<Uri> Requests { get; } = [];

    /// <summary>
    /// A chain as one host process builds it, reading at <paramref name="at"/>. Its history store writes to
    /// <paramref name="database"/>, an in-memory database of its own when none is given.
    /// </summary>
    public IFundamentalsService BuildChain(
        DateTimeOffset? at = null, string yahooCapture = OctoberYahoo, Action<DbContextOptionsBuilder>? database = null)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<TimeProvider>(new FixedTimeProvider(at ?? OctoberCapture));
        services.AddSingleton<ICurrentUser>(new FixedCurrentUser(null));
        var inMemory = $"fundamentals-chain-{Guid.NewGuid():N}";
        services.AddDbContext<ResearchDbContext>(database ?? (o => o.UseInMemoryDatabase(inMemory)));
        services.AddSingleton<ISecEdgarService, SecEdgarService>();
        services.AddFundamentalsChain(new ConfigurationBuilder().Build());

        // Only the HTTP edge is replaced: the last primary handler configured for a named client wins.
        services.AddHttpClient(SecEdgarService.HttpClientName)
            .ConfigurePrimaryHttpMessageHandler(() => new FixtureHandler(r => Respond(r, yahooCapture)));
        services.AddHttpClient(YahooFundamentalsSource.HttpClientName)
            .ConfigurePrimaryHttpMessageHandler(() => new FixtureHandler(r => Respond(r, yahooCapture)));

        return services.BuildServiceProvider().GetRequiredService<IFundamentalsService>();
    }

    public static async Task<ThesisMonitorRunSummary> RunMonitorAsync(IFundamentalsService chain, params InvestmentThesis[] theses)
    {
        var repo = new Mock<IThesisRepository>();
        repo.Setup(r => r.ListUnscopedAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(theses);
        var journal = new Mock<IThesisEventRepository>();
        journal.Setup(r => r.ListUnscopedAsync(It.IsAny<Guid>(), null, It.IsAny<CancellationToken>())).ReturnsAsync([]);
        var handler = new RunThesisMonitorCommandHandler(
            repo.Object,
            chain,
            Mock.Of<IMarketDataService>(),
            Mock.Of<IAlertGeneratorService>(),
            Mock.Of<IThesisEventRecorder>(),
            journal.Object,
            Mock.Of<ICoinSymbolReader>(r => r.ReadAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())
                == Task.FromResult<IReadOnlySet<string>>(new HashSet<string>())),
            NullLogger<RunThesisMonitorCommandHandler>.Instance);
        return await handler.Handle(new RunThesisMonitorCommand(Guid.NewGuid()), CancellationToken.None);
    }

    public static InvestmentThesis Thesis(string ticker, params ThesisInvalidationTrigger[] triggers) => new()
    {
        Ticker = ticker,
        ThesisText = $"{ticker} thesis",
        InvalidationTriggers = [.. triggers],
    };

    private HttpResponseMessage Respond(HttpRequestMessage request, string yahooCapture)
    {
        var uri = request.RequestUri!;
        Requests.Add(uri);

        if (uri.Host.EndsWith("yahoo.com", StringComparison.Ordinal))
        {
            var symbol = uri.AbsolutePath[(uri.AbsolutePath.LastIndexOf('/') + 1)..];
            var yahooFile = Path.Combine(FixtureDir, "Yahoo", $"{symbol}-fundamentals-timeseries{yahooCapture}.json");
            return Json(File.Exists(yahooFile) ? File.ReadAllText(yahooFile) : YahooEmptyAnswer);
        }

        string? file = null;
        if (uri.AbsolutePath.EndsWith("/company_tickers.json", StringComparison.Ordinal))
        {
            file = "company_tickers-subset.json";
        }
        else if (uri.AbsolutePath.StartsWith("/api/xbrl/companyconcept/", StringComparison.Ordinal))
        {
            file = uri.AbsolutePath["/api/xbrl/companyconcept/".Length..].Replace('/', '-');
        }

        var path = file is null ? null : Path.Combine(FixtureDir, "Edgar", file);
        return path is not null && File.Exists(path)
            ? Json(File.ReadAllText(path))
            : new HttpResponseMessage(HttpStatusCode.NotFound);
    }

    private static HttpResponseMessage Json(string body)
        => new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private sealed class FixtureHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(respond(request));
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
