using System.ComponentModel;
using FinanceSentry.Core.Cqrs;
using FinanceSentry.Mcp.Abstractions;
using FinanceSentry.Modules.Research.API.Responses;
using FinanceSentry.Modules.Research.Application.Queries;
using ModelContextProtocol.Server;

namespace FinanceSentry.Mcp.Tools;

[McpServerToolType]
public sealed class GetResearchContextTool(
    IQueryHandler<GetResearchContextQuery, ResearchContextPacketDto> handler,
    IIdentityResolver identity)
{
    [McpServerTool(Name = "get_research_context")]
    [Description("Returns the thesis summary for a thesis or ticker: its text, whether it is broken, when it last "
        + "changed and the narrative falsifiers that would break it. Use it before answering \"what breaks this "
        + "thesis?\". This is non-authoritative research context only — it is never the source for current "
        + "portfolio, account, or risk numbers; use the structured tools for those. Scoped to the "
        + "authenticated MCP identity. A null thesis in the response means no thesis context exists.")]
    public async Task<ResearchContextPacketDto?> ExecuteAsync(
        [Description("Thesis GUID. Required when ticker is omitted.")] Guid? thesisId = null,
        [Description("Ticker symbol. Required when thesisId is omitted.")] string? ticker = null,
        CancellationToken cancellationToken = default)
    {
        var userId = identity.GetUserId();
        if (userId is null || (thesisId is null && string.IsNullOrWhiteSpace(ticker)))
        {
            return null;
        }

        return await handler.Handle(new GetResearchContextQuery(userId.Value, thesisId, ticker), cancellationToken);
    }
}
