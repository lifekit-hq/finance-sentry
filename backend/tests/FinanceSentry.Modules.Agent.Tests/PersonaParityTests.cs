namespace FinanceSentry.Modules.Agent.Tests;

using System.Reflection;
using System.Text;
using FinanceSentry.Mcp.Tools;
using FinanceSentry.Modules.Agent.Application.Services;
using FinanceSentry.Modules.Agent.Tests.Support;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ModelContextProtocol.Server;
using Xunit;

/// <summary>
/// US3 parity guard: both runtimes compose the same core, so the shared operating laws appear in each;
/// but only the OpenClaw compose carries OpenClaw-only mechanics — proving the runtime split holds.
/// </summary>
public sealed class PersonaParityTests
{
    private static readonly string[] SharedCoreLaws =
    [
        "materiality",
        "Tier-3 line",
        "Stay-invested",
        "Three-layer",
    ];

    private static string BrowserPrompt() =>
        new PersonaComposer(
            Options.Create(new AgentOptions { PersonaRootPath = RepoPaths.RepoRoot() }),
            NullLogger<PersonaComposer>.Instance).Compose();

    private static string OpenClawAgentsFile() => string.Join(
        "\n\n---\n\n",
        RepoPaths.ReadLedgerFile("persona.core.md").Trim(),
        RepoPaths.ReadLedgerFile("adapters/openclaw.md").Trim()) + "\n";

    private static string OpenClawPrompt() => OpenClawAgentsFile() + RepoPaths.ReadLedgerFile("user.md").Trim();

    // The workspace rulebook budget (lifekit-stack#1083): every OpenClaw agent's AGENTS.md stays under 8 KB.
    private const int OpenClawRulebookMaxBytes = 8192;

    [Fact]
    public void OpenClawCompose_StaysUnderTheRulebookBudget()
    {
        Encoding.UTF8.GetByteCount(OpenClawAgentsFile()).Should().BeLessThan(OpenClawRulebookMaxBytes);
    }

    [Fact]
    public void OpenClawCompose_HoldsRulesOnly()
    {
        OpenClawAgentsFile().Should()
            .NotMatchRegex(@"(19|20)\d\d-\d\d", "dates belong in the vault")
            .And.NotContainAny("Denys", "Dublin", "Ireland")
            .And.NotContainAny("currently", "temporarily", "as of", "for now", "no longer");
    }

    [Fact]
    public void BothComposes_InstructRecordingEveryCallAndReadingTheTrackRecord()
    {
        // Ledger gave calls in Telegram but never routed them through the queue, so there was no hit rate.
        foreach (var prompt in new[] { BrowserPrompt(), OpenClawPrompt() })
        {
            prompt.Should().Contain("Record each call you make to the owner")
                .And.Contain("through `propose_recommendation`")
                .And.Contain("never relabel one to force a proposal through")
                .And.Contain("Asked how you are doing → `get_track_record`");
        }
    }

    [Fact]
    public void BothComposes_CarryTheEventLinkRule()
    {
        BrowserPrompt().Should().Contain("`appUrl`").And.Contain("never invent a link");
        OpenClawPrompt().Should().Contain("`appUrl`").And.Contain("never invent a link");
    }

    [Fact]
    public void BothComposes_ShareTheCoreLaws()
    {
        var browser = BrowserPrompt();
        var openclaw = OpenClawPrompt();

        foreach (var law in SharedCoreLaws)
        {
            browser.Should().Contain(law, $"the browser persona must carry the shared law '{law}'");
            openclaw.Should().Contain(law, $"the OpenClaw persona must carry the shared law '{law}'");
        }
    }

    [Fact]
    public void OnlyOpenClaw_CarriesOpenClawMechanics()
    {
        var browser = BrowserPrompt();
        var openclaw = OpenClawPrompt();

        openclaw.Should().Contain("A2A envelope");
        openclaw.Should().Contain("Kit routes tasks");
        openclaw.Should().Contain("MCP.financeSentry.<camelCase>").And.Contain("getPendingCompanionEvents");

        browser.Should().NotContain("A2A envelope");
        browser.Should().NotContain("Kit routes tasks");
    }

    [Fact]
    public void OpenClaw_PointsAtTheFrameworkPrimer()
    {
        // The MCP resource FinanceFrameworkPrimerResource serves; the primer is the only big-picture source.
        OpenClawPrompt().Should().Contain("""MCP.financeSentry.resources.read({uri:"finance-framework://primer"})""");
    }

    [Fact]
    public void OpenClaw_RecordsCorrectionsThroughTheCorrectionLogTool()
    {
        // The persona names the Code Mode callable of the MCP tool that keeps the correction log.
        var toolName = typeof(RecordLedgerCorrectionTool).GetMethod(nameof(RecordLedgerCorrectionTool.ExecuteAsync))!
            .GetCustomAttribute<McpServerToolAttribute>()!.Name;
        toolName.Should().Be("record_ledger_correction");

        OpenClawPrompt().Should().Contain("MCP.financeSentry.recordLedgerCorrection");
    }
}
