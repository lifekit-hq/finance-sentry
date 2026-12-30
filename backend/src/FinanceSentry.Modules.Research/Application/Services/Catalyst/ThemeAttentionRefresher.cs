namespace FinanceSentry.Modules.Research.Application.Services.Catalyst;

using FinanceSentry.Modules.Research.Application.Services.ReferenceUniverse;
using FinanceSentry.Modules.Research.Domain.Catalyst;
using FinanceSentry.Modules.Research.Domain.ReferenceUniverse;
using FinanceSentry.Modules.Research.Domain.Repositories;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

/// <summary>
/// What one attention refresh did. <see cref="Note"/> says why a run that stored nothing is not a failure (switched off, or no
/// phrase to ask).
/// </summary>
public sealed record AttentionRefreshSummary(
    bool Ran, int Themes, int Phrases, int DaysWritten, int Failed, int Unmeasured, string? Note = null, int AlreadyMeasured = 0)
{
    public static AttentionRefreshSummary Disabled { get; } = new(false, 0, 0, 0, 0, 0, "Catalyst:Enabled or Catalyst:AttentionEnabled is false");
}

/// <summary>An attention refresh that failed, naming the step it failed in so a job-failure alert can be read from the log.</summary>
public sealed class ThemeAttentionRefreshException(string step, string message, Exception? inner = null, bool onlyFeedFailures = false)
    : InvalidOperationException(message, inner)
{
    public string Step { get; } = step;

    /// <summary>
    /// True when every failure of the run was a phrase GDELT did not answer: the provider's soft failure the job's retries are for,
    /// not a defect. False when one of this app's own steps failed.
    /// </summary>
    public bool OnlyFeedFailures { get; } = onlyFeedFailures;
}

/// <summary>
/// Stores GDELT article volume per theme phrase (discovery funnel stage 7). The themes are the reference universe's (the stage 3
/// lists, plus any theme declared in <c>ReferenceUniverse:Themes</c> that the weekly refresh has not materialised yet); the words
/// that mean each theme in the press are <see cref="CatalystOptions.ThemePhrases"/>. Requests are spaced wider than GDELT's one per
/// five seconds and a throttled phrase is retried after a wait (<see cref="IGdeltTimelineClient"/>). A phrase GDELT still will not
/// answer is counted and logged at Warning, never Error, since it is the provider's soft failure and not a defect, and the others
/// are still stored; the run then throws a <see cref="ThemeAttentionRefreshException"/> naming the step and the failed count, so the
/// job ends Failed instead of leaving a stale measure looking current. No model is called.
/// <para>
/// A phrase already measured since the start of the run's UTC day is not asked again. GDELT answers only a minority of requests from
/// this host whatever the spacing, so a run rarely gets every phrase; the job's retries then ask only the phrases still missing
/// instead of re-asking all of them and losing a different share each time. A phrase GDELT answered with no articles stores no row,
/// so it is asked again on a retry.
/// </para>
/// </summary>
public sealed class ThemeAttentionRefresher(
    IReferenceUniverseReader reference,
    IGdeltTimelineClient gdelt,
    IThemeAttentionRepository repository,
    IOptions<CatalystOptions> options,
    IOptions<ReferenceUniverseOptions> referenceOptions,
    TimeProvider clock,
    ILogger<ThemeAttentionRefresher> logger)
{
    private const string Source = "gdelt";

    private readonly CatalystOptions _options = options.Value;

    public async Task<AttentionRefreshSummary> RefreshAsync(CancellationToken ct = default)
    {
        if (!_options.Enabled || !_options.AttentionEnabled)
        {
            logger.LogInformation("Theme attention refresh is off (Catalyst:Enabled or Catalyst:AttentionEnabled is false)");
            return AttentionRefreshSummary.Disabled;
        }

        var step = "read-themes";
        try
        {
            var now = clock.GetUtcNow();
            var themes = (await reference.GetListsAsync(ct))
                .Where(l => l.Kind == "theme")
                .Select(l => l.ListKey)
                .Concat(referenceOptions.Value.Themes.Keys.Select(ReferenceListKeys.Theme))
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal)
                .ToList();

            var phrasesByTheme = _options.ThemePhrases
                .ToDictionary(p => ReferenceListKeys.Theme(p.Key), p => p.Value, StringComparer.Ordinal);

            step = "read-measured";
            var dayStart = new DateTimeOffset(now.UtcDateTime.Date, TimeSpan.Zero);
            var measuredToday = (await repository.ListDaysAsync(
                    null, DateOnly.FromDateTime(dayStart.UtcDateTime).AddDays(-Math.Max(1, _options.GdeltTimespanDays)), ct))
                .Where(d => d.MeasuredAt >= dayStart)
                .Select(d => (d.Theme, d.Phrase))
                .ToHashSet();

            int phrases = 0, written = 0, failed = 0, unmeasured = 0, alreadyMeasured = 0;
            foreach (var theme in themes)
            {
                if (!phrasesByTheme.TryGetValue(theme, out var words) || words.Count == 0)
                {
                    unmeasured++;
                    logger.LogWarning("Theme attention: {Theme} has no phrase in Catalyst:ThemePhrases, so it is not measured", theme);
                    continue;
                }

                foreach (var phrase in words.Where(w => !string.IsNullOrWhiteSpace(w)).Select(w => w.Trim()).Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    phrases++;
                    if (measuredToday.Contains((theme, phrase)))
                    {
                        alreadyMeasured++;
                        continue;
                    }

                    IReadOnlyList<GdeltDay> volume;
                    step = "fetch-volume";
                    try
                    {
                        volume = await gdelt.GetDailyVolumeAsync(phrase, _options.GdeltTimespanDays, ct);
                    }
                    catch (CatalystFeedException ex)
                    {
                        failed++;
                        logger.LogWarning(
                            ex, "Theme attention: the volume of {Phrase} ({Theme}) could not be read; the job's next retry asks again",
                            phrase, theme);
                        continue;
                    }

                    step = "store-volume";
                    written += await repository.UpsertDaysAsync(
                        [.. volume.Select(d => new ThemeAttentionDay
                        {
                            Theme = theme,
                            Phrase = phrase,
                            Day = d.Day,
                            Articles = d.Articles,
                            TotalArticles = d.TotalArticles,
                            Source = Source,
                            MeasuredAt = now,
                        })],
                        ct);
                }
            }

            step = "prune";
            await repository.PruneAsync(DateOnly.FromDateTime(now.UtcDateTime).AddDays(-_options.AttentionRetentionDays), ct);
            logger.LogInformation(
                "Theme attention: {Themes} theme(s), {Phrases} phrase(s), {AlreadyMeasured} already measured today, {Days} day(s) written, {Failed} failed, {Unmeasured} theme(s) without a phrase",
                themes.Count, phrases, alreadyMeasured, written, failed, unmeasured);

            if (phrases == 0)
            {
                const string NoInput = "no theme has a phrase in Catalyst:ThemePhrases, so there is nothing to measure";
                logger.LogWarning("Theme attention refresh skipped: {Reason}", NoInput);
                return new AttentionRefreshSummary(true, themes.Count, 0, 0, 0, unmeasured, NoInput);
            }

            if (failed > 0)
            {
                step = "fetch-volume";
                throw new ThemeAttentionRefreshException(
                    step, $"Theme attention could not read {failed} of {phrases} phrase(s); the others were stored.",
                    onlyFeedFailures: true);
            }

            return new AttentionRefreshSummary(true, themes.Count, phrases, written, failed, unmeasured, AlreadyMeasured: alreadyMeasured);
        }
        catch (Exception ex) when (ex is not ThemeAttentionRefreshException and not OperationCanceledException)
        {
            throw new ThemeAttentionRefreshException(step, $"Theme attention failed in step {step}: {ex.Message}", ex);
        }
    }
}
