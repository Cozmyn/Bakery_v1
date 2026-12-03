from pathlib import Path
p=Path('backend/Services/AICohortFlowServices.cs')
s=p.read_text()
# Fix includeNotReady query
s=s.replace('if (!req.IncludeNotReady) query = query.Where(x => !x.ExpectedDownstreamReadyAtUtc.HasValue || x.ExpectedDownstreamReadyAtUtc.Value <= nowUtc || x.IsPartial);',
'''if (!req.IncludeNotReady)
            query = query.Where(x => !x.ExpectedDownstreamReadyAtUtc.HasValue || x.ExpectedDownstreamReadyAtUtc.Value <= nowUtc);''')
# Insert maturity state method before MaturityTier
old='''    private static int MaturityTier(AICohortFlowWindow c, DateTime nowUtc)
    {
        var minutes = Math.Max(0, (nowUtc - c.BucketStartUtc).TotalMinutes);
        if (minutes >= 80) return 80;
        if (minutes >= 60) return 60;
        if (minutes >= 40) return 40;
        if (minutes >= 20) return 20;
        return 0;
    }
'''
new='''    private static object MaturityState(AICohortFlowWindow c, DateTime nowUtc)
    {
        var downstreamReady = c.ExpectedDownstreamReadyAtUtc.HasValue && c.ExpectedDownstreamReadyAtUtc.Value <= nowUtc;
        var staleIncomplete = c.IsPartial && c.ExpectedDownstreamReadyAtUtc.HasValue && c.ExpectedDownstreamReadyAtUtc.Value <= nowUtc;
        var bucketAgeMinutes = Math.Max(0, Math.Round((nowUtc - c.BucketStartUtc).TotalMinutes, 1));
        var label = c.IsMatured && !c.IsPartial
            ? "mature"
            : staleIncomplete
                ? "stale_incomplete"
                : c.IsPartial
                    ? "partial_waiting_downstream"
                    : bucketAgeMinutes < 20
                        ? "early_signal"
                        : "not_mature";
        return new
        {
            label,
            bucketAgeMinutes,
            isMatured = c.IsMatured,
            isPartial = c.IsPartial,
            expectedDownstreamReadyAtUtc = c.ExpectedDownstreamReadyAtUtc,
            downstreamReady,
            staleIncomplete,
            explanation = label switch
            {
                "mature" => "Server evidence says the cohort is mature and not partial.",
                "stale_incomplete" => "The cohort is old enough for downstream data, but it remains incomplete or ambiguous.",
                "partial_waiting_downstream" => "The cohort is partial and is still waiting for downstream evidence.",
                "early_signal" => "Early signal only; downstream evidence is not mature.",
                _ => "The cohort is not mature enough for fine-tuning advice."
            }
        };
    }

    private static int MaturityTier(AICohortFlowWindow c, DateTime nowUtc)
    {
        if (!c.IsMatured || c.IsPartial) return 0;
        var minutes = Math.Max(0, (nowUtc - c.BucketStartUtc).TotalMinutes);
        if (minutes >= 80) return 80;
        if (minutes >= 60) return 60;
        if (minutes >= 40) return 40;
        if (minutes >= 20) return 20;
        return 0;
    }
'''
if old not in s:
    raise SystemExit('MaturityTier block not found')
s=s.replace(old,new)
# Modify ReviewAsync response
old='''        var c = await ResolveCohortAsync(req, ct);
        if (c == null) return new { status = "no_cohort", adviceAvailable = false, reason = "Run Review last 20 minutes first." };
        var refreshRecommended = c.IsPartial || !c.IsMatured || (c.ExpectedDownstreamReadyAtUtc.HasValue && c.ExpectedDownstreamReadyAtUtc.Value <= (req.NowUtc ?? DateTime.UtcNow));
        return new
        {
            status = "review_ready",
            advisoryOnly = true,
            cohort = c,
            canCreateAdvice = IsEligibleForAdvice(c).Eligible,
            maturity = c.IsMatured ? "mature" : "early_or_partial",
            noAdviceReasons = NoAdviceReasons(c),
            refreshPerformed = false,
            refreshRecommended,
            refreshEndpoint = "POST /ai-advisor/cohorts/refresh-mature",
            evidenceBoundary = "Fine-tune review reads the currently stored AI cohort evidence and does not silently refresh or modify production."
        };
'''
new='''        var c = await ResolveCohortAsync(req, ct);
        if (c == null) return new { status = "no_cohort", adviceAvailable = false, reason = "Run Review last 20 minutes first." };
        var nowUtc = req.NowUtc ?? DateTime.UtcNow;
        var refreshRecommended = c.IsPartial || !c.IsMatured || (c.ExpectedDownstreamReadyAtUtc.HasValue && c.ExpectedDownstreamReadyAtUtc.Value <= nowUtc);
        var selectedById = req.CohortFlowWindowId.HasValue;
        return new
        {
            status = "review_ready",
            advisoryOnly = true,
            cohort = c,
            selectedCohortFlowWindowId = c.Id,
            evidenceSelectionMode = selectedById ? "explicit_cohort_id" : "run_resolution_fallback",
            canCreateAdvice = IsEligibleForAdvice(c).Eligible,
            maturity = c.IsMatured ? "mature" : "early_or_partial",
            maturityState = MaturityState(c, nowUtc),
            noAdviceReasons = NoAdviceReasons(c),
            refreshPerformed = false,
            refreshRecommended,
            refreshEndpoint = "POST /ai-advisor/cohorts/refresh-mature",
            evidenceBoundary = "Fine-tune review reads the selected stored AI cohort evidence and does not silently refresh or modify production. Prefer passing cohortFlowWindowId so advice cannot resolve to a different cohort."
        };
'''
if old not in s:
    raise SystemExit('ReviewAsync block not found')
s=s.replace(old,new)
# Modify CreateAdvice response start and return
old='''        var c = await ResolveCohortAsync(req, ct);
        if (c == null) return new { status = "no_cohort", adviceAvailable = false, reason = "Run Review last 20 minutes first." };
        var duplicateCutoff = DateTime.UtcNow.AddMinutes(-Math.Max(1, _prediction.MinMinutesBetweenSimilarAdvice));
'''
new='''        var c = await ResolveCohortAsync(req, ct);
        if (c == null) return new { status = "no_cohort", adviceAvailable = false, reason = "Run Review last 20 minutes first." };
        var selectedById = req.CohortFlowWindowId.HasValue;
        var duplicateCutoff = DateTime.UtcNow.AddMinutes(-Math.Max(1, _prediction.MinMinutesBetweenSimilarAdvice));
'''
if old not in s:
    raise SystemExit('CreateAdvice start block not found')
s=s.replace(old,new)
s=s.replace('''                recommendation = existingRecent,
                refreshPerformed = false,
                duplicateSuppressed = true,''', '''                recommendation = existingRecent,
                selectedCohortFlowWindowId = c.Id,
                evidenceSelectionMode = selectedById ? "explicit_cohort_id" : "run_resolution_fallback",
                maturityState = MaturityState(c, req.NowUtc ?? DateTime.UtcNow),
                refreshPerformed = false,
                duplicateSuppressed = true,''')
s=s.replace('''        return new { status = rec.AdviceAvailable ? "advice_created" : "no_advice", advisoryOnly = true, recommendation = rec, refreshPerformed = false, evidenceBoundary = "Advice creation uses stored AI cohort evidence only and never modifies machines, recipes, or production settings." };
''', '''        return new
        {
            status = rec.AdviceAvailable ? "advice_created" : "no_advice",
            advisoryOnly = true,
            recommendation = rec,
            selectedCohortFlowWindowId = c.Id,
            evidenceSelectionMode = selectedById ? "explicit_cohort_id" : "run_resolution_fallback",
            maturityState = MaturityState(c, req.NowUtc ?? DateTime.UtcNow),
            refreshPerformed = false,
            evidenceBoundary = "Advice creation uses the selected stored AI cohort evidence only and never modifies machines, recipes, or production settings."
        };
''')
# Modify summary to include maturity states
s=s.replace('''            latest,
            latestPartial,
            latestMature,
            latestFineTuneReady,''', '''            latest,
            latestPartial,
            latestMature,
            latestFineTuneReady,
            latestMaturityState = latest == null ? null : MaturityState(latest, DateTime.UtcNow),
            latestPartialMaturityState = latestPartial == null ? null : MaturityState(latestPartial, DateTime.UtcNow),
            latestMatureMaturityState = latestMature == null ? null : MaturityState(latestMature, DateTime.UtcNow),
            latestFineTuneReadyMaturityState = latestFineTuneReady == null ? null : MaturityState(latestFineTuneReady, DateTime.UtcNow),''')
p.write_text(s)
