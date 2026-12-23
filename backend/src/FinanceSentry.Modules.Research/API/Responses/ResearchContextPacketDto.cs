namespace FinanceSentry.Modules.Research.API.Responses;

public record ResearchContextPacketDto(
    string SubjectType,
    Guid? SubjectId,
    string? Ticker,
    ResearchContextThesisDto? Thesis,
    DateTimeOffset RetrievedAt);

/// <summary>Null <see cref="ResearchContextPacketDto.Thesis"/> means no thesis context exists for the subject.</summary>
public record ResearchContextThesisDto(
    Guid Id,
    string Ticker,
    string Summary,
    bool IsBroken,
    DateTimeOffset UpdatedAt,
    IReadOnlyList<string>? NarrativeFalsifiers = null);
