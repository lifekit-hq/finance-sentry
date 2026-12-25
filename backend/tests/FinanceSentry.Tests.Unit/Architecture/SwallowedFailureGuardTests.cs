namespace FinanceSentry.Tests.Unit.Architecture;

using System.Text.RegularExpressions;
using FluentAssertions;
using Xunit;

/// <summary>
/// finance-sentry#1625: a failure must reach its owner, never arrive as an empty or null result. A catch-all that does
/// not rethrow is where that happens, so every one in the MCP tools and the core modules is listed below with the reason
/// its failure is still surfaced. A new one fails <see cref="Every_swallowing_catch_all_has_a_verdict"/> until it is
/// rewritten to throw or given a verdict here.
/// </summary>
public sealed partial class SwallowedFailureGuardTests
{
    private const string Background = "background job or hosted service: the failure is logged and retried on the next run, and no caller reads a result";
    private const string Health = "the failure is recorded as connection health (a state the Accounts page and get_sync_health show)";

    // File (relative to backend/src) -> how many swallowing catch-alls it holds, and why each is correct.
    private static readonly Dictionary<string, (int Count, string Verdict)> Verdicts = new()
    {
        ["FinanceSentry.Mcp/Tools/GetBookPerformanceTool.cs"] = (1, "the returns still stand and the result carries incomeUnavailable"),
        ["FinanceSentry.Mcp/Tools/GetSyncHealthTool.cs"] = (6, "this tool reports failures: each catch becomes an error entry, except the connection-health read, which leaves each provider's own status columns in place"),
        ["FinanceSentry.Mcp/Tools/ListTransactionsTool.cs"] = (1, "the account lookup only labels currency and provider, and a missing label reads \"unknown\", never a made-up value"),
        ["FinanceSentry.Mcp/Tools/RecordRiskRemeasurementTool.cs"] = (1, "the capacity read is advice beside a write that was recorded; the field is documented as omitted when unreadable"),
        ["FinanceSentry.Core/Services/BookFiguresService.cs"] = (1, "the source is listed as stale in the result"),
        ["FinanceSentry.Modules.Wealth/Application/Queries/GetFinancialProfileQuery.cs"] = (1, "the section reports dataQuality Missing"),
        ["FinanceSentry.Modules.Wealth/Application/Services/ConnectionHealthLabels.cs"] = (1, "labels are decoration over each account's own status columns, which still show"),
        ["FinanceSentry.Modules.Wealth/Infrastructure/Jobs/FireBriefJob.cs"] = (1, "the exception is returned to the caller that raises the failure alert"),
        ["FinanceSentry.Modules.Wealth/Infrastructure/Jobs/NetWorthSnapshotCatchUpHostedService.cs"] = (1, Background),
        ["FinanceSentry.Modules.Auth/API/Controllers/AuthController.cs"] = (1, "the local sign-out completed; only the identity provider's end-session URL is missing, and it is logged"),
        ["FinanceSentry.Modules.Auth/Infrastructure/Authorization/MemberAccountCreator.cs"] = (1, "best-effort extra after the account exists"),
        ["FinanceSentry.Modules.Auth/Infrastructure/Jobs/AccountPurgeJob.cs"] = (1, Background),
        ["FinanceSentry.Modules.BankSync/API/Controllers/BankSyncController.cs"] = (1, "a bank callback is a page in the person's browser: the failure is logged and they land on Accounts with its error code"),
        ["FinanceSentry.Modules.BankSync/Application/Commands/EnableBankingConnectCommands.cs"] = (1, "the inline first sync failed; the scheduler retries it and records its failure"),
        ["FinanceSentry.Modules.BankSync/Application/Commands/FinalizeTrueLayerConnectCommand.cs"] = (1, "the inline reconnect sync failed; the scheduler retries it and records its failure"),
        ["FinanceSentry.Modules.BankSync/Application/Connections/BankConnectionHealth.cs"] = (7, "this is the connection-health recorder: it must not throw into the sync that called it, and a read it cannot make is logged"),
        ["FinanceSentry.Modules.BankSync/Application/Connections/BankConnectionHealthProbe.cs"] = (3, Health),
        ["FinanceSentry.Modules.BankSync/Application/Services/AccountDiscoveryService.cs"] = (4, "one broken connection is skipped and marked, so the others still discover"),
        ["FinanceSentry.Modules.BankSync/Application/Services/AccountLifecycle.cs"] = (1, "alert housekeeping after the account was retired"),
        ["FinanceSentry.Modules.BankSync/Application/Services/ScheduledSyncService.cs"] = (8, Health),
        ["FinanceSentry.Modules.BankSync/Application/Services/TransactionRecategorizationService.cs"] = (1, "per-account best effort; the next pass retries"),
        ["FinanceSentry.Modules.BankSync/Infrastructure/Jobs/CategorySpikeDetectionJob.cs"] = (2, Background),
        ["FinanceSentry.Modules.BankSync/Infrastructure/Jobs/CoverageSentinelJob.cs"] = (2, Background),
        ["FinanceSentry.Modules.BankSync/Infrastructure/Jobs/DuplicateChargeDetectionJob.cs"] = (2, Background),
        ["FinanceSentry.Modules.BankSync/Infrastructure/Jobs/FamilyClearingStatementJob.cs"] = (1, Background),
        ["FinanceSentry.Modules.BankSync/Infrastructure/Jobs/FxSpreadDetectionJob.cs"] = (3, Background),
        ["FinanceSentry.Modules.BankSync/Infrastructure/Jobs/HangfireSetup.cs"] = (1, Background),
        ["FinanceSentry.Modules.BankSync/Infrastructure/Jobs/SubscriptionDetectionJob.cs"] = (1, Background),
        ["FinanceSentry.Modules.BankSync/Infrastructure/Maintenance/RetiredPendingRepairService.cs"] = (1, "per-account best effort; the rows stay pending and the next sync settles them"),
        ["FinanceSentry.Modules.BankSync/Infrastructure/Monobank/MonobankEurRateSource.cs"] = (1, "the last known rate is served and the next call retries after one cache lifetime"),
        ["FinanceSentry.Modules.BankSync/Infrastructure/Persistence/BankSyncCredentialRevoker.cs"] = (2, "revoking at the provider is best effort once the credential is deleted here"),
        ["FinanceSentry.Modules.BrokerageSync/Application/Connect/InzhurConnector.cs"] = (2, "the connection is made; the first read and the alert resolution are retried by the sync job"),
        ["FinanceSentry.Modules.BrokerageSync/Infrastructure/IBKR/OAuth/IbkrOAuthAdapter.cs"] = (1, "cash is supplementary and the ledger endpoint can 403 on read-only sessions; the skip is logged"),
        ["FinanceSentry.Modules.BrokerageSync/Infrastructure/Jobs/IBKRSyncJob.cs"] = (3, Health),
        ["FinanceSentry.Modules.BrokerageSync/Infrastructure/Jobs/IbkrFlexBackfillJob.cs"] = (2, Health),
        ["FinanceSentry.Modules.BrokerageSync/Infrastructure/Jobs/IbkrFlexIncrementalSyncJob.cs"] = (4, Health),
        ["FinanceSentry.Modules.BrokerageSync/Infrastructure/Jobs/InzhurKeepAliveJob.cs"] = (1, Background),
        ["FinanceSentry.Modules.BrokerageSync/Infrastructure/Jobs/InzhurSyncJob.cs"] = (3, Health),
        ["FinanceSentry.Modules.CryptoSync/Infrastructure/Jobs/CryptoExchangeSyncJob.cs"] = (3, Health),
    };

    private static readonly string[] ScannedRoots =
    [
        "FinanceSentry.Mcp/Tools",
        "FinanceSentry.Core",
        "FinanceSentry.Modules.BankSync",
        "FinanceSentry.Modules.BrokerageSync",
        "FinanceSentry.Modules.CryptoSync",
        "FinanceSentry.Modules.Wealth",
        "FinanceSentry.Modules.Auth",
    ];

    [Fact]
    public void Every_swallowing_catch_all_has_a_verdict()
    {
        var found = SourceFiles()
            .Select(f => (File: f.Relative, Count: CountSwallowingCatchAlls(File.ReadAllText(f.Full))))
            .Where(f => f.Count > 0)
            .ToDictionary(f => f.File, f => f.Count);

        var unlisted = found.Where(f => !Verdicts.ContainsKey(f.Key) || Verdicts[f.Key].Count != f.Value)
            .Select(f => $"{f.Key}: {f.Value} found, {(Verdicts.TryGetValue(f.Key, out var v) ? v.Count : 0)} listed")
            .Concat(Verdicts.Keys.Where(k => !found.ContainsKey(k)).Select(k => $"{k}: listed but none found"));

        unlisted.Should().BeEmpty(
            "a catch-all that does not rethrow turns a failure into an empty or null result (finance-sentry#1625): " +
            "let the exception propagate (MCP tools surface it through McpToolErrorSurfacing), or return a typed failure, " +
            "or list the file here with the reason the failure is still seen");
    }

    [Fact]
    public void A_catch_all_returning_empty_is_blocked()
    {
        const string source = """
            try { return await handler.Handle(query, ct); }
            catch (Exception ex) { logger.LogWarning(ex, "unavailable"); return []; }
            """;

        CountSwallowingCatchAlls(source).Should().Be(1);
    }

    [Fact]
    public void A_bare_catch_returning_null_is_blocked()
    {
        CountSwallowingCatchAlls("try { Read(); } catch { return null; }").Should().Be(1);
    }

    [Fact]
    public void A_catch_all_that_rethrows_is_allowed()
    {
        const string source = """
            try { await Run(); }
            catch (Exception ex) { logger.LogWarning(ex, "failed"); throw; }
            """;

        CountSwallowingCatchAlls(source).Should().Be(0);
    }

    [Fact]
    public void A_catch_of_a_specific_type_is_allowed()
    {
        CountSwallowingCatchAlls("try { Read(); } catch (HttpRequestException) { return []; }").Should().Be(0);
    }

    [Fact]
    public void A_filtered_catch_all_is_still_a_catch_all()
    {
        CountSwallowingCatchAlls(
            "try { Read(); } catch (Exception ex) when (ex is not OperationCanceledException) { return null; }")
            .Should().Be(1);
    }

    /// <summary>Counts catch clauses that catch everything (bare, or <c>Exception</c>) and never throw.</summary>
    internal static int CountSwallowingCatchAlls(string source)
    {
        var code = LineComment().Replace(source, string.Empty);
        var count = 0;
        foreach (Match keyword in CatchKeyword().Matches(code))
        {
            var at = SkipSpace(code, keyword.Index + keyword.Length);
            string? caught = null;
            if (code[at] == '(')
            {
                var end = EndOfGroup(code, at, '(', ')');
                caught = code[(at + 1)..(end - 1)].Trim().Split(' ')[0];
                at = SkipSpace(code, end);
            }

            if (string.CompareOrdinal(code, at, "when", 0, 4) == 0)
                at = SkipSpace(code, EndOfGroup(code, SkipSpace(code, at + 4), '(', ')'));

            if (code[at] != '{')
                continue;

            if (caught is not null and not "Exception" and not "System.Exception")
                continue;

            if (!ThrowKeyword().IsMatch(code[at..EndOfGroup(code, at, '{', '}')]))
                count++;
        }

        return count;
    }

    private static int SkipSpace(string s, int i)
    {
        while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
        return i;
    }

    private static int EndOfGroup(string s, int open, char opener, char closer)
    {
        var depth = 0;
        for (var i = open; i < s.Length; i++)
        {
            if (s[i] == opener) depth++;
            else if (s[i] == closer && --depth == 0) return i + 1;
        }

        throw new InvalidOperationException($"Unbalanced '{opener}' at {open}.");
    }

    private static IEnumerable<(string Full, string Relative)> SourceFiles()
    {
        var src = RepoSrc();
        foreach (var root in ScannedRoots)
        {
            foreach (var file in Directory.EnumerateFiles(Path.Combine(src, root), "*.cs", SearchOption.AllDirectories))
            {
                var relative = Path.GetRelativePath(src, file).Replace('\\', '/');
                if (relative.Contains("/obj/") || relative.Contains("/bin/") || relative.Contains("/Migrations/"))
                    continue;
                yield return (file, relative);
            }
        }
    }

    private static string RepoSrc()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "backend", "src");
            if (Directory.Exists(candidate)) return candidate;
        }

        throw new DirectoryNotFoundException($"backend/src not found above {AppContext.BaseDirectory}");
    }

    [GeneratedRegex(@"//[^\n]*")]
    private static partial Regex LineComment();

    [GeneratedRegex(@"\bcatch\b")]
    private static partial Regex CatchKeyword();

    [GeneratedRegex(@"\bthrow\b")]
    private static partial Regex ThrowKeyword();
}
