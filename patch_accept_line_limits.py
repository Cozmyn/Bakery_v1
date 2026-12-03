from pathlib import Path
p = Path('/mnt/data/work_limit_accept/backend/Services/AICohortFlowServices.cs')
s = p.read_text()
old = '''        // Real line model: P1 -> P2 preserves one-to-one physical alignment.
        // After P2, product order can be randomized. VIS sequence numbers are accepted as
        // physical cohort membership only when the site explicitly verifies that VIS carries
        // the original P1/P2 identity. Station-local VIS sequence numbers are evidence of
        // VIS observations only, not physical product lineage.
        var visIdentityMode = NormalizeIdentityMode(_configuration.GetValue<string>("Advisor:Cohort:VisIdentityMode") ?? "TimeCountOnly");
        var visCanUseCarriedSequenceIdentity = IsCarriedPhysicalIdentity(visIdentityMode);
        var p3IdentityMode = NormalizeIdentityMode(_configuration.GetValue<string>("Advisor:Cohort:P3IdentityMode") ?? "TimeCountOnly");
        var packagingIdentityMode = NormalizeIdentityMode(_configuration.GetValue<string>("Advisor:Cohort:PackagingIdentityMode") ?? "TimeCountOnly");
        var visDelayMinutes = _configuration.GetValue<int?>("Advisor:Cohort:P1ToVisDelayMinutes") ?? 7;
        var visSearchMinutes = _configuration.GetValue<int?>("Advisor:Cohort:VisSearchWindowMinutes") ?? 10;
        var visStart = start.AddMinutes(visDelayMinutes);
        var visEnd = end.AddMinutes(visDelayMinutes).AddMinutes(visSearchMinutes);
        var visTimeWindow = await _db.VisualDefectEvents.AsNoTracking()
            .Where(x => x.RunId == run.Id && x.TsUtc >= visStart && x.TsUtc < visEnd)
            .OrderBy(x => x.TsUtc)
            .ToListAsync(ct);
        var visBySequence = sequenceUsable && visCanUseCarriedSequenceIdentity
            ? await _db.VisualDefectEvents.AsNoTracking()
                .Where(x => x.RunId == run.Id && p1SeqList.Contains(x.PieceSeqIndex))
                .OrderBy(x => x.PieceSeqIndex).ThenBy(x => x.TsUtc)
                .ToListAsync(ct)
            : new List<VisualDefectEvent>();
        var visSequenceCoveragePct = AICohortJson.Pct(CountDistinctVisProducts(visBySequence), p1PhysicalCount) ?? 0m;
        var visSequenceThresholdPct = _configuration.GetValue<decimal?>("Advisor:Cohort:VisSequenceCoverageThresholdPct") ?? 50m;
        var visMatchedByVerifiedIdentity = visCanUseCarriedSequenceIdentity && sequenceUsable && visBySequence.Count > 0 && visSequenceCoveragePct >= visSequenceThresholdPct;
        var vis = visMatchedByVerifiedIdentity ? visBySequence : visTimeWindow;
        var visMatchingMode = visMatchedByVerifiedIdentity ? "sequence_membership_carried_identity_verified" : (visCanUseCarriedSequenceIdentity ? "time_window_inferred_sequence_missing_or_incomplete" : "time_window_inferred_identity_not_verified");
        if (!visMatchedByVerifiedIdentity)
        {
            var warning = visCanUseCarriedSequenceIdentity
                ? "VIS/VIES carried identity was configured, but sequence membership was unavailable or below threshold; VIS is matched by delayed time window with lower trust."
                : "VIS/VIES PieceSeqIndex is not accepted as physical identity because VIS identity mode is not carried/verified; VIS is matched by delayed time window with lower trust.";
            dataQuality = AddQualityWarning(dataQuality, warning);
        }

        dataQuality = AddDownstreamSequenceQuality(dataQuality, p2Raw, Array.Empty<MeasurementEvent>(), vis);
'''
new = '''        // Real line model accepted for this bakery line:
        // P1 -> P2 preserves physical layout and can be checked one-to-one.
        // After P2, VIS/VIES receives the same product flow very quickly but in shuffled order.
        // No products are expected to be lost before VIS, so VIS is evaluated as a short
        // delayed 20-minute cohort by time/count, not by exact physical identity.
        // P3 is also time-window inferred after VIS/manual sorting; fewer products at P3
        // are expected because manual sorting can remove products.
        var downstreamIdentityModel = "P1_P2_STRICT__VIS_TIME_COUNT__P3_TIME_COUNT_AFTER_MANUAL_SORT__PACKAGING_TIME_COUNT";
        var visDelayMinutes = _configuration.GetValue<int?>("Advisor:Cohort:P1ToVisDelayMinutes") ?? 7;
        var visSearchMinutes = _configuration.GetValue<int?>("Advisor:Cohort:VisSearchWindowMinutes") ?? 10;
        var visStart = start.AddMinutes(visDelayMinutes);
        var visEnd = end.AddMinutes(visDelayMinutes).AddMinutes(visSearchMinutes);
        var vis = await _db.VisualDefectEvents.AsNoTracking()
            .Where(x => x.RunId == run.Id && x.TsUtc >= visStart && x.TsUtc < visEnd)
            .OrderBy(x => x.TsUtc)
            .ToListAsync(ct);
        var visMatchingMode = "time_count_cohort_fast_flow";
        var visCoveragePct = AICohortJson.Pct(CountDistinctVisProducts(vis), p1PhysicalCount) ?? 0m;
        if (vis.Count == 0)
            dataQuality = AddQualityWarning(dataQuality, "VIS/VIES has no observations in the delayed cohort window; review is allowed but downstream defect evidence is missing.");
        else if (visCoveragePct < (_configuration.GetValue<decimal?>("Advisor:Cohort:MinimumVisCoveragePctForGoodQuality") ?? 70m))
            dataQuality = AddQualityWarning(dataQuality, $"VIS/VIES product count is lower than expected for the P1/P2 20-minute cohort ({visCoveragePct:0.#}% coverage). Treat VIS conclusions as lower trust.");

        dataQuality = AddDownstreamSequenceQuality(dataQuality, p2Raw, Array.Empty<MeasurementEvent>(), vis);
'''
if old not in s:
    raise SystemExit('VIS block not found')
s = s.replace(old, new)
# update Evidence call signature variables
s = s.replace('c.EvidenceJson = Evidence(p1Cohort, p2, vis, visMatchingMode, visSequenceCoveragePct, visIdentityMode, p3IdentityMode, packagingIdentityMode, visStart, visEnd, p3,',
              'c.EvidenceJson = Evidence(p1Cohort, p2, vis, visMatchingMode, visCoveragePct, downstreamIdentityModel, visStart, visEnd, p3,')
# update Evidence signature and body
s = s.replace('private static string Evidence(IReadOnlyCollection<MeasurementEvent> p1, IReadOnlyCollection<MeasurementEvent> p2, IReadOnlyCollection<VisualDefectEvent> vis, string visMatchingMode, decimal visSequenceCoveragePct, string visIdentityMode, string p3IdentityMode, string packagingIdentityMode, DateTime visStart, DateTime visEnd,',
              'private static string Evidence(IReadOnlyCollection<MeasurementEvent> p1, IReadOnlyCollection<MeasurementEvent> p2, IReadOnlyCollection<VisualDefectEvent> vis, string visMatchingMode, decimal visCoveragePct, string downstreamIdentityModel, DateTime visStart, DateTime visEnd,')
old_id = '''        identitySemantics = new
        {
            p1ToP2 = "StrictCarriedPieceSeq",
            visIdentityMode,
            p3IdentityMode,
            packagingIdentityMode,
            visIdentityAccepted = visMatchingMode == "sequence_membership_carried_identity_verified",
            rule = "Downstream station sequence numbers are not physical identity unless explicitly configured as carried/verified identity."
        },
        stageMatching = new
        {
            p1ToP2 = "strict one-to-one by PieceSeqIndex/row/position while product layout is preserved",
            vis = visMatchingMode == "sequence_membership_carried_identity_verified" ? "verified carried VIS PieceSeqIndex membership; VIS random order is accepted because physical identity is explicitly configured" : "time-window inferred after P2 because VIS sequence identity is not verified as carried physical identity",
            p3 = "time-window inferred after VIS/manual sorting because products can be removed before P3 and order is randomized",
            packaging = "time + product count inferred; no bread-to-box identity exists"
        },
'''
new_id = '''        identitySemantics = new
        {
            model = downstreamIdentityModel,
            p1ToP2 = "strict one-to-one physical layout",
            vis = "time/count cohort after P2; all P1/P2 products are expected to pass VIS quickly but order can shuffle",
            p3 = "time/count cohort after VIS and manual sorting; products can be removed before P3",
            packaging = "time + product count inferred from masterdata products-per-box and paired box weights",
            rule = "The system does not invent product identity after P2. VIS, P3, and packaging are interpreted as 20-minute cohort/count evidence."
        },
        stageMatching = new
        {
            p1ToP2 = "strict one-to-one by PieceSeqIndex/row/position while product layout is preserved",
            vis = "time/count cohort after P2; order may shuffle by seconds, but no products are expected to be lost before VIS",
            p3 = "time/count inferred after VIS/manual sorting because products can be removed before P3",
            packaging = "time + product count inferred; no bread-to-box identity exists"
        },
'''
if old_id not in s:
    raise SystemExit('identity block not found')
s = s.replace(old_id, new_id)
old_vis = '''            matching = visMatchingMode,
            sequenceCoveragePct = visSequenceCoveragePct,
            identityMode = visIdentityMode,
            physicalIdentityAccepted = visMatchingMode == "sequence_membership_carried_identity_verified",
            matchingPolicy = visMatchingMode == "sequence_membership_carried_identity_verified" ? "VIS/VIES rows are matched by verified carried PieceSeqIndex membership; physical order is ignored because VIS order is random but identity is explicitly carried." : "VIS/VIES rows are matched by delayed time window because VIS PieceSeqIndex is missing, incomplete, or not verified as carried physical identity.",
            aggregationPolicy = "VIS/VIES defect rows are aggregated by distinct PieceSeqIndex when available so one product with multiple defect events counts as one defective product.",
'''
new_vis = '''            matching = visMatchingMode,
            cohortCoveragePct = visCoveragePct,
            identityMode = "time_count_cohort",
            physicalIdentityAccepted = false,
            matchingPolicy = "VIS/VIES is evaluated as a delayed 20-minute time/count cohort after P2. Product order can shuffle by seconds, but all P1/P2 products are expected to pass VIS before manual sorting.",
            aggregationPolicy = "VIS/VIES defect rows are aggregated by distinct PieceSeqIndex when available so one product with multiple defect events counts as one defective product; this is an aggregation aid, not a one-to-one lineage claim.",
'''
if old_vis not in s:
    raise SystemExit('vis evidence block not found')
s = s.replace(old_vis, new_vis)
# update trust explanation strings
s = s.replace('var p1p2visp3 = p2Ratio >= 0.95m && visRatio > 0m && p3Ratio > 0m ? "P1/P2 are strictly aligned; VIS/P3 downstream evidence is available but must follow configured identity/inference policy" : "P1/P2 or downstream VIS/P3 evidence is partial";',
              'var p1p2visp3 = p2Ratio >= 0.95m && visRatio > 0m && p3Ratio > 0m ? "P1/P2 are strictly aligned; VIS/P3 downstream cohort evidence is available by time/count" : "P1/P2 or downstream VIS/P3 cohort evidence is partial";')
s = s.replace('var linkageText = "P1 to P2 is strict one-to-one; VIS uses carried sequence identity only when explicitly verified; otherwise VIS is time-window inferred; P3 is inferred by time window because manual sorting can remove products before P3";',
              'var linkageText = "P1 to P2 is strict one-to-one; VIS is evaluated by the delayed 20-minute time/count cohort because products pass VIS quickly but can shuffle order; P3 is inferred by time/count after manual sorting because products can be removed before P3";')
# evidence limitations
s = s.replace('limitations.Add("Only P1 to P2 is strict one-to-one by default. VIS is product-identity matching only when carried identity is explicitly verified; P3 remains inferred after manual sorting.");',
              'limitations.Add("Only P1 to P2 is strict one-to-one. VIS, P3, and packaging are evaluated by 20-minute cohort/time/count evidence; no product identity is invented after P2.");')
# replace advice VIS gate text/method
s = s.replace('if (!visGate.Ok)\n            return (false, "vis_sequence_membership_too_weak", $"Fine-tuning advice requires verified carried VIS/VIES identity with coverage >= {_prediction.MinimumVisSequenceCoveragePctForAdvice:0.#}%. {visGate.Reason}");',
              'if (!visGate.Ok)\n            return (false, "vis_cohort_evidence_too_weak", $"Fine-tuning advice requires sufficient VIS/VIES time-count cohort coverage before manual sorting. {visGate.Reason}");')
s = s.replace('private (bool Ok, string Reason) VisSequenceGate(AICohortFlowWindow c)\n    {\n        try\n        {\n            using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(c.EvidenceJson) ? "{}" : c.EvidenceJson);\n            if (doc.RootElement.TryGetProperty("vis", out var vis))\n            {\n                var matching = vis.TryGetProperty("matching", out var m) ? m.GetString() : null;\n                var coverage = vis.TryGetProperty("sequenceCoveragePct", out var cov) && cov.ValueKind == JsonValueKind.Number && cov.TryGetDecimal(out var value) ? value : (decimal?)null;\n                if (string.Equals(matching, "sequence_membership_carried_identity_verified", StringComparison.OrdinalIgnoreCase) && coverage.HasValue && coverage.Value >= _prediction.MinimumVisSequenceCoveragePctForAdvice)\n                    return (true, "VIS carried-identity sequence membership is strong enough for conservative advice.");\n                return (false, $"VIS matching mode is \'{matching ?? "unknown"}\' and sequence coverage is {(coverage.HasValue ? coverage.Value.ToString("0.#") + "%" : "unknown")}. Review is allowed, but advice is blocked.");\n            }\n        }\n        catch (JsonException) { }\n        return (false, "VIS evidence is missing or unreadable.");\n    }',
'''private (bool Ok, string Reason) VisSequenceGate(AICohortFlowWindow c)
    {
        try
        {
            using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(c.EvidenceJson) ? "{}" : c.EvidenceJson);
            if (doc.RootElement.TryGetProperty("vis", out var vis))
            {
                var matching = vis.TryGetProperty("matching", out var m) ? m.GetString() : null;
                var coverage = vis.TryGetProperty("cohortCoveragePct", out var cov) && cov.ValueKind == JsonValueKind.Number && cov.TryGetDecimal(out var value) ? value : (decimal?)null;
                if (string.Equals(matching, "time_count_cohort_fast_flow", StringComparison.OrdinalIgnoreCase) && coverage.HasValue && coverage.Value >= _prediction.MinimumVisSequenceCoveragePctForAdvice)
                    return (true, "VIS/VIES time-count cohort coverage is strong enough for conservative advice.");
                return (false, $"VIS matching mode is '{matching ?? "unknown"}' and cohort coverage is {(coverage.HasValue ? coverage.Value.ToString("0.#") + "%" : "unknown")}. Review is allowed, but advice is blocked.");
            }
        }
        catch (JsonException) { }
        return (false, "VIS evidence is missing or unreadable.");
    }''')
# Adjust no advice reason in comments? not necessary.
p.write_text(s)
