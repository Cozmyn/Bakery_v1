using System.Diagnostics;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Bakery.Api.Data;
using Bakery.Api.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Bakery.Api.Services;

public sealed record AILlamaReasoningRequest(Guid? CohortId = null, Guid? RecommendationCandidateId = null, bool Force = false);

public sealed class LlamaReasoningOptions
{
    public bool Enabled { get; set; } = false;
    public string Provider { get; set; } = "Ollama";
    public string Endpoint { get; set; } = "http://localhost:11434";
    public string Model { get; set; } = "llama3.1";
    public int MaxContextTokens { get; set; } = 32768;
    public int MaxOutputTokens { get; set; } = 1200;
    public int ContextSafetyMarginPct { get; set; } = 70;
    public int MaxRowFeatures { get; set; } = 40;
    public int MaxStageFeatures { get; set; } = 75;
    public int MaxSensitivityModels { get; set; } = 20;
    public int MinApprovedHistoricalCohorts { get; set; } = 10;
    public bool AllowReviewEvidenceFallback { get; set; } = true;
    public bool IncludeLlmGeneratedEvidenceInReasoning { get; set; } = false;
    public int MaxLlmDerivedEvidenceSharePct { get; set; } = 0;
    public decimal MinimumEvidenceQualityScoreForLlama { get; set; } = 70m;
    public decimal MaximumPoisoningRiskScoreForLlama { get; set; } = 40m;
    public int MaxProviderResponseBytes { get; set; } = 262144;
    public int MaxErrorResponseBytes { get; set; } = 2048;
    public string SystemPromptFile { get; set; } = "Prompts/ai_llama_system_prompt.md";
    public string PromptVersion { get; set; } = "ai_llama_system_prompt.v2";
    public double Temperature { get; set; } = 0.1;
    public double TopP { get; set; } = 0.9;
    public int TimeoutSeconds { get; set; } = 30;
    public int MaxEvidenceCohorts { get; set; } = 40;
    public string ReasoningMode { get; set; } = "deterministic-evidence-only";
    public bool RequireDeterministicEvidenceOnly { get; set; } = true;
    public bool StoreReasoningTrace { get; set; } = true;
    public bool FallbackToDeterministicOnly { get; set; } = true;
}

public sealed record LlamaProviderResponse(string Content, string RawJson, int? ResponseTokenEstimate, long DurationMs);

public sealed class LlamaHttpInferenceClient
{
    private readonly HttpClient _http;
    public LlamaHttpInferenceClient(HttpClient http) { _http = http; }

    public async Task<LlamaProviderResponse> GenerateAsync(
        LlamaReasoningOptions options,
        string systemPrompt,
        string userPrompt,
        int deterministicSeed,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(options.Endpoint)) throw new InvalidOperationException("Llama:Endpoint is required when Llama is enabled.");
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(Math.Max(1, options.TimeoutSeconds)));
        var sw = Stopwatch.StartNew();
        var provider = options.Provider.Trim().ToLowerInvariant();
        var endpoint = options.Endpoint.TrimEnd('/');
        HttpResponseMessage response;
        if (provider is "ollama" or "ollama-compatible")
        {
            var body = new
            {
                model = options.Model,
                stream = false,
                options = new
                {
                    temperature = options.Temperature,
                    top_p = options.TopP,
                    num_ctx = options.MaxContextTokens,
                    num_predict = options.MaxOutputTokens,
                    seed = deterministicSeed
                },
                messages = new[]
                {
                    new { role = "system", content = systemPrompt },
                    new { role = "user", content = userPrompt }
                }
            };
            response = await SendJsonAsync($"{endpoint}/api/chat", body, cts.Token);
        }
        else if (provider is "llama.cpp" or "llamacpp" or "llama-cpp")
        {
            var prompt = $"SYSTEM:\n{systemPrompt}\n\nUSER:\n{userPrompt}\n\nASSISTANT JSON:";
            var body = new
            {
                prompt,
                temperature = options.Temperature,
                top_p = options.TopP,
                n_predict = options.MaxOutputTokens,
                seed = deterministicSeed,
                cache_prompt = false
            };
            response = await SendJsonAsync($"{endpoint}/completion", body, cts.Token);
        }
        else
        {
            var body = new
            {
                model = options.Model,
                system = systemPrompt,
                prompt = userPrompt,
                temperature = options.Temperature,
                topP = options.TopP,
                maxContextTokens = options.MaxContextTokens,
                maxOutputTokens = options.MaxOutputTokens,
                seed = deterministicSeed
            };
            response = await SendJsonAsync(endpoint, body, cts.Token);
        }

        using var ownedResponse = response;
        if (!response.IsSuccessStatusCode)
        {
            var errorSnippet = await ReadLimitedStringAsync(response.Content, Math.Max(1, options.MaxErrorResponseBytes), cts.Token, truncate: true);
            throw new HttpRequestException($"Llama provider returned {(int)response.StatusCode}: {errorSnippet}", null, response.StatusCode);
        }

        var raw = await ReadLimitedStringAsync(response.Content, Math.Max(1, options.MaxProviderResponseBytes), cts.Token);
        sw.Stop();
        var content = ExtractContent(raw);
        return new LlamaProviderResponse(content, string.IsNullOrWhiteSpace(raw) ? "{}" : raw, EstimateTokens(content), sw.ElapsedMilliseconds);
    }

    private async Task<HttpResponseMessage> SendJsonAsync<T>(string endpoint, T body, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = JsonContent.Create(body, options: AIHistoricalLearningJson.Options)
        };
        return await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
    }

    private static async Task<string> ReadLimitedStringAsync(HttpContent content, int maxBytes, CancellationToken ct, bool truncate = false)
    {
        if (!truncate && content.Headers.ContentLength is long length && length > maxBytes)
            throw new InvalidOperationException($"Llama provider response exceeded {maxBytes} bytes; refusing to load oversized response into memory.");
        await using var stream = await content.ReadAsStreamAsync(ct);
        using var buffer = new MemoryStream(capacity: Math.Min(maxBytes, 8192));
        var chunk = new byte[8192];
        var total = 0;
        while (true)
        {
            var read = await stream.ReadAsync(chunk.AsMemory(0, Math.Min(chunk.Length, Math.Max(0, maxBytes - total))), ct);
            if (read == 0) break;
            await buffer.WriteAsync(chunk.AsMemory(0, read), ct);
            total += read;
            if (total >= maxBytes)
            {
                var extra = await stream.ReadAsync(chunk.AsMemory(0, 1), ct);
                if (extra > 0 && !truncate) throw new InvalidOperationException($"Llama provider response exceeded {maxBytes} bytes; refusing to load oversized response into memory.");
                break;
            }
        }
        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    private static string ExtractContent(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
        try
        {
            using var doc = JsonDocument.Parse(raw);
            var root = doc.RootElement;
            if (root.TryGetProperty("message", out var msg) && msg.ValueKind == JsonValueKind.Object && msg.TryGetProperty("content", out var content)) return content.GetString() ?? string.Empty;
            if (root.TryGetProperty("response", out var response)) return response.GetString() ?? string.Empty;
            if (root.TryGetProperty("content", out var direct)) return direct.GetString() ?? string.Empty;
            if (root.TryGetProperty("choices", out var choices) && choices.ValueKind == JsonValueKind.Array && choices.GetArrayLength() > 0)
            {
                var first = choices[0];
                if (first.TryGetProperty("message", out var choiceMsg) && choiceMsg.TryGetProperty("content", out var choiceContent)) return choiceContent.GetString() ?? string.Empty;
                if (first.TryGetProperty("text", out var text)) return text.GetString() ?? string.Empty;
            }
        }
        catch { }
        return raw;
    }

    public static int EstimateTokens(string text) => string.IsNullOrEmpty(text) ? 0 : Math.Max(1, text.Length / 4);
}

public sealed class AILlamaReasoningService
{
    private const string OutputSchemaVersion = "llama-reasoning-output.v1";
    private readonly AppDbContext _db;
    private readonly LlamaHttpInferenceClient _client;
    private readonly LlamaReasoningOptions _options;

    public AILlamaReasoningService(AppDbContext db, LlamaHttpInferenceClient client, IOptions<LlamaReasoningOptions> options)
    {
        _db = db;
        _client = client;
        _options = options.Value;
    }

    public object GetStatus()
    {
        return new
        {
            enabled = _options.Enabled,
            provider = _options.Provider,
            endpointConfigured = !string.IsNullOrWhiteSpace(_options.Endpoint),
            model = _options.Model,
            maxContextTokens = _options.MaxContextTokens,
            maxOutputTokens = _options.MaxOutputTokens,
            contextSafetyMarginPct = _options.ContextSafetyMarginPct,
            maxRowFeatures = _options.MaxRowFeatures,
            maxStageFeatures = _options.MaxStageFeatures,
            maxSensitivityModels = _options.MaxSensitivityModels,
            includeLlmGeneratedEvidenceInReasoning = _options.IncludeLlmGeneratedEvidenceInReasoning,
            maxLlmDerivedEvidenceSharePct = _options.MaxLlmDerivedEvidenceSharePct,
            minimumEvidenceQualityScoreForLlama = _options.MinimumEvidenceQualityScoreForLlama,
            maximumPoisoningRiskScoreForLlama = _options.MaximumPoisoningRiskScoreForLlama,
            maxProviderResponseBytes = _options.MaxProviderResponseBytes,
            promptVersion = _options.PromptVersion,
            validatorVersion = LlamaReasoningOutputValidator.ValidatorVersion,
            machineControlPolicyVersion = AiMachineControlPolicyValidator.ValidatorVersion,
            temperature = _options.Temperature,
            topP = _options.TopP,
            timeoutSeconds = _options.TimeoutSeconds,
            maxEvidenceCohorts = _options.MaxEvidenceCohorts,
            reasoningMode = _options.ReasoningMode,
            requireDeterministicEvidenceOnly = _options.RequireDeterministicEvidenceOnly,
            storeReasoningTrace = _options.StoreReasoningTrace,
            fallbackToDeterministicOnly = _options.FallbackToDeterministicOnly,
            advisoryOnly = true,
            safetyBoundary = "Llama reasons over deterministic evidence only. It cannot write to PLC, SCADA, HMI, recipes, machine settings, line speed, temperatures, proofing, oven, cooler/freezer, packaging settings, or production controls."
        };
    }

    public async Task<object> GenerateReasoningAsync(AILlamaReasoningRequest request, CancellationToken ct)
    {
        var context = await BuildEvidenceContextAsync(request, ct, reducedForTokenBudget: false);
        if (context.Cohort is null) return new { status = "no_cohort", advisoryOnly = true, message = "Analyze a 10-minute P1-anchored cohort first." };

        var systemPrompt = SystemPrompt();
        var evidencePacketJson = AIHistoricalLearningJson.Json(context.EvidencePacket);
        var deterministicJson = BuildDeterministicOutputJson(context);
        var promptJson = BuildPromptJson(evidencePacketJson, systemPrompt);
        var promptTokenEstimate = LlamaHttpInferenceClient.EstimateTokens(promptJson);
        var tokenBudget = ContextTokenBudget();
        var evidenceReducedForTokenBudget = false;

        if (promptTokenEstimate > tokenBudget)
        {
            context = await BuildEvidenceContextAsync(request, ct, reducedForTokenBudget: true);
            evidencePacketJson = AIHistoricalLearningJson.Json(context.EvidencePacket);
            deterministicJson = BuildDeterministicOutputJson(context);
            promptJson = BuildPromptJson(evidencePacketJson, systemPrompt);
            promptTokenEstimate = LlamaHttpInferenceClient.EstimateTokens(promptJson);
            evidenceReducedForTokenBudget = true;
        }

        var trace = new AILlamaReasoningTrace
        {
            CohortId = context.Cohort.CohortId,
            RecommendationCandidateId = context.Candidate?.Id,
            LlamaEnabled = _options.Enabled,
            Provider = _options.Enabled ? _options.Provider : "DeterministicOnly",
            Endpoint = RedactEndpoint(_options.Endpoint),
            Model = _options.Model,
            ReasoningMode = _options.ReasoningMode,
            OutputSchemaVersion = OutputSchemaVersion,
            PromptVersion = _options.PromptVersion,
            SystemPromptHash = Sha256(systemPrompt),
            EvidencePacketHash = Sha256(evidencePacketJson),
            EvidenceGovernanceVersion = context.EvidenceGovernance.GovernanceVersion,
            EvidenceQualityScore = context.EvidenceGovernance.EvidenceQualityScore,
            PoisoningRiskScore = context.EvidenceGovernance.PoisoningRiskScore,
            LlmDerivedEvidenceCount = context.EvidenceGovernance.LlmDerivedEvidenceCount,
            ReviewEvidenceCount = context.EvidenceGovernance.ReviewEvidenceCount,
            ReviewEvidenceIncluded = context.EvidenceGovernance.ReviewEvidenceIncluded,
            PrimaryEvidenceEligible = context.EvidenceGovernance.PrimaryEvidenceEligible,
            EvidenceSourceBreakdownJson = AIHistoricalLearningJson.Json(context.EvidenceGovernance.SourceBreakdown),
            EvidenceGovernanceWarningsJson = AIHistoricalLearningJson.Json(context.EvidenceGovernance.Warnings),
            ValidatorVersion = LlamaReasoningOutputValidator.ValidatorVersion,
            EvidenceReducedForTokenBudget = evidenceReducedForTokenBudget,
            ContextBudgetTokens = tokenBudget,
            EvidencePacketJson = evidencePacketJson,
            PromptJson = promptJson,
            ParsedResponseJson = deterministicJson,
            MissingEvidenceJson = AIHistoricalLearningJson.Json(context.MissingEvidence),
            PromptTokenEstimate = promptTokenEstimate,
            ValidationStatus = "DeterministicFallback",
            SafetyStatus = "AdvisoryOnly",
            FallbackUsed = true,
            Source = "ai-llama-reasoning"
        };

        if (promptTokenEstimate > tokenBudget)
        {
            trace.ValidationStatus = "EvidenceOverflowFallback";
            trace.RejectionReason = $"Evidence packet estimate {promptTokenEstimate} tokens exceeds safe budget {tokenBudget}; deterministic fallback used.";
            trace.SchemaValidationErrorsJson = AIHistoricalLearningJson.Json(new[] { trace.RejectionReason });
            await PersistTraceAsync(trace, deterministicJson, context, ct);
            return new { status = "llama_evidence_overflow_fallback", advisoryOnly = true, reason = trace.RejectionReason, reasoning = JsonDocument.Parse(deterministicJson).RootElement.Clone(), traceId = trace.Id };
        }

        if (!context.EvidenceGovernance.PrimaryEvidenceEligible
            || context.EvidenceGovernance.EvidenceQualityScore < _options.MinimumEvidenceQualityScoreForLlama
            || context.EvidenceGovernance.PoisoningRiskScore >= _options.MaximumPoisoningRiskScoreForLlama)
        {
            trace.ValidationStatus = "EvidenceGovernanceFallback";
            trace.RejectionReason = $"Evidence governance blocked LLM provider call: quality={context.EvidenceGovernance.EvidenceQualityScore}, poisoningRisk={context.EvidenceGovernance.PoisoningRiskScore}.";
            trace.SchemaValidationErrorsJson = AIHistoricalLearningJson.Json(context.EvidenceGovernance.Warnings.Count == 0 ? new[] { trace.RejectionReason } : context.EvidenceGovernance.Warnings);
            await PersistTraceAsync(trace, deterministicJson, context, ct);
            return new { status = "llama_evidence_governance_fallback", advisoryOnly = true, reason = trace.RejectionReason, reasoning = JsonDocument.Parse(deterministicJson).RootElement.Clone(), traceId = trace.Id };
        }

        if (!_options.Enabled)
        {
            trace.RejectionReason = "Llama is disabled by configuration; deterministic reasoning packet was stored.";
            await PersistTraceAsync(trace, deterministicJson, context, ct);
            return new { status = "deterministic_only", advisoryOnly = true, llamaEnabled = false, reasoning = JsonDocument.Parse(deterministicJson).RootElement.Clone(), traceId = trace.Id };
        }

        try
        {
            trace.ProviderCallAttempted = true;
            var providerResponse = await _client.GenerateAsync(_options, systemPrompt, UserPrompt(evidencePacketJson), SeedFromEvidence(evidencePacketJson), ct);
            trace.DurationMs = providerResponse.DurationMs;
            trace.RawResponseJson = SafeJsonObject("providerRaw", providerResponse.RawJson);
            trace.ResponseTokenEstimate = providerResponse.ResponseTokenEstimate;
            var parsed = TryParseAssistantJson(providerResponse.Content, out var normalizedJson, out var parseError);
            if (!parsed)
            {
                trace.ValidationStatus = "RejectedSchema";
                trace.RejectionReason = parseError;
                trace.SchemaValidationErrorsJson = AIHistoricalLearningJson.Json(new[] { parseError ?? "Llama returned non-JSON output." });
                if (!_options.FallbackToDeterministicOnly)
                {
                    await PersistTraceOnlyAsync(trace, ct);
                    return new { status = "llama_rejected", advisoryOnly = true, reason = trace.RejectionReason, traceId = trace.Id };
                }
                await PersistTraceAsync(trace, deterministicJson, context, ct);
                return new { status = "llama_rejected_fallback", advisoryOnly = true, reason = trace.RejectionReason, reasoning = JsonDocument.Parse(deterministicJson).RootElement.Clone(), traceId = trace.Id };
            }

            var validationErrors = ValidateLlamaOutput(normalizedJson!, context).ToList();
            if (validationErrors.Count > 0)
            {
                trace.ValidationStatus = "RejectedSafetyOrEvidence";
                trace.RejectionReason = string.Join("; ", validationErrors.Take(4));
                trace.SchemaValidationErrorsJson = AIHistoricalLearningJson.Json(validationErrors);
                if (!_options.FallbackToDeterministicOnly)
                {
                    await PersistTraceOnlyAsync(trace, ct);
                    return new { status = "llama_rejected", advisoryOnly = true, reason = trace.RejectionReason, traceId = trace.Id };
                }
                await PersistTraceAsync(trace, deterministicJson, context, ct);
                return new { status = "llama_rejected_fallback", advisoryOnly = true, reason = trace.RejectionReason, reasoning = JsonDocument.Parse(deterministicJson).RootElement.Clone(), traceId = trace.Id };
            }

            trace.ParsedResponseJson = normalizedJson!;
            trace.ValidationStatus = "Accepted";
            trace.SafetyStatus = "AdvisoryOnlyValidated";
            trace.FallbackUsed = false;
            trace.UsedInDecision = true;
            await PersistTraceAsync(trace, normalizedJson!, context, ct);
            return new { status = "llama_reasoning_created", advisoryOnly = true, noMachineControl = true, reasoning = JsonDocument.Parse(normalizedJson!).RootElement.Clone(), traceId = trace.Id };
        }
        catch (Exception ex) when (_options.FallbackToDeterministicOnly)
        {
            trace.ValidationStatus = "ProviderErrorFallback";
            trace.RejectionReason = ex.Message.Length > 280 ? ex.Message[..280] : ex.Message;
            trace.SchemaValidationErrorsJson = AIHistoricalLearningJson.Json(new[] { trace.RejectionReason });
            await PersistTraceAsync(trace, deterministicJson, context, ct);
            return new { status = "llama_provider_error_fallback", advisoryOnly = true, reason = trace.RejectionReason, reasoning = JsonDocument.Parse(deterministicJson).RootElement.Clone(), traceId = trace.Id };
        }
    }

    public async Task<object> GetLatestReasoningAsync(Guid? cohortId, CancellationToken ct)
    {
        var trace = await LatestTraceQuery(cohortId).FirstOrDefaultAsync(ct);
        if (trace is null) return new { status = "empty", advisoryOnly = true };
        return new
        {
            status = "ok",
            advisoryOnly = true,
            trace = new
            {
                trace.Id,
                trace.CohortId,
                trace.RecommendationCandidateId,
                trace.LlamaEnabled,
                trace.ProviderCallAttempted,
                trace.FallbackUsed,
                trace.UsedInDecision,
                trace.Provider,
                trace.Model,
                trace.ReasoningMode,
                trace.OutputSchemaVersion,
                trace.PromptVersion,
                trace.ValidatorVersion,
                trace.ValidationStatus,
                trace.SafetyStatus,
                trace.RejectionReason,
                trace.PromptTokenEstimate,
                trace.ResponseTokenEstimate,
                trace.ContextBudgetTokens,
                trace.EvidenceReducedForTokenBudget,
                trace.EvidenceGovernanceVersion,
                trace.EvidenceQualityScore,
                trace.PoisoningRiskScore,
                trace.LlmDerivedEvidenceCount,
                trace.ReviewEvidenceCount,
                trace.ReviewEvidenceIncluded,
                trace.PrimaryEvidenceEligible,
                evidenceGovernanceWarnings = JsonDocument.Parse(trace.EvidenceGovernanceWarningsJson).RootElement.Clone(),
                evidenceSourceBreakdown = JsonDocument.Parse(trace.EvidenceSourceBreakdownJson).RootElement.Clone(),
                trace.DurationMs,
                trace.ReasonedAtUtc,
                parsedReasoning = JsonDocument.Parse(trace.ParsedResponseJson).RootElement.Clone(),
                missingEvidence = JsonDocument.Parse(trace.MissingEvidenceJson).RootElement.Clone(),
                schemaValidationErrors = JsonDocument.Parse(trace.SchemaValidationErrorsJson).RootElement.Clone()
            }
        };
    }

    public async Task<object> GetLatestReasoningAuditAsync(Guid? cohortId, CancellationToken ct)
    {
        var trace = await LatestTraceQuery(cohortId).FirstOrDefaultAsync(ct);
        if (trace is null) return new { status = "empty", advisoryOnly = true };
        return new { status = "ok", advisoryOnly = true, sensitive = true, trace };
    }


    public async Task<object> GetEvidenceGovernanceAsync(Guid? cohortId, CancellationToken ct)
    {
        var query = _db.AIEvidenceGovernanceAssessments.AsNoTracking().AsQueryable();
        if (cohortId.HasValue) query = query.Where(x => x.CohortId == cohortId.Value);
        var latest = await query.OrderByDescending(x => x.AssessedAtUtc).FirstOrDefaultAsync(ct);
        if (latest is null) return new { status = "empty", advisoryOnly = true };
        return new
        {
            status = "ok",
            advisoryOnly = true,
            latest.Id,
            latest.CohortId,
            latest.RecommendationCandidateId,
            latest.LlamaReasoningTraceId,
            latest.GovernanceVersion,
            latest.EvidenceQualityScore,
            latest.PoisoningRiskScore,
            latest.TotalEvidenceItems,
            latest.ApprovedEvidenceCount,
            latest.ReviewEvidenceCount,
            latest.LlmDerivedEvidenceCount,
            latest.ReviewEvidenceIncluded,
            latest.PrimaryEvidenceEligible,
            latest.Status,
            sourceBreakdown = JsonDocument.Parse(latest.SourceBreakdownJson).RootElement.Clone(),
            warnings = JsonDocument.Parse(latest.WarningsJson).RootElement.Clone(),
            latest.AssessedAtUtc
        };
    }

    public async Task<object> ApproveLlmEvidenceSummaryAsync(Guid traceId, string approvedBy, string? reason, CancellationToken ct)
    {
        var trace = await _db.AILlamaReasoningTraces.FirstOrDefaultAsync(x => x.Id == traceId, ct);
        if (trace is null) return new { status = "not_found", advisoryOnly = true, traceId };
        if (!trace.RecommendationCandidateId.HasValue) return new { status = "no_candidate", advisoryOnly = true, traceId };

        var candidate = await _db.AINumericRecommendationCandidates.FirstOrDefaultAsync(x => x.Id == trace.RecommendationCandidateId.Value, ct);
        if (candidate is null) return new { status = "candidate_not_found", advisoryOnly = true, traceId, trace.RecommendationCandidateId };

        candidate.LlmGeneratedTextApprovedForEvidence = true;
        candidate.OperatorSummarySource = "HumanApprovedLlmSummary";
        candidate.EngineerAuditSummarySource = "HumanApprovedLlmSummary";
        candidate.EvidenceGovernanceStatus = "HumanApprovedLlmSummary";
        candidate.EvidenceGovernanceWarning = string.IsNullOrWhiteSpace(reason)
            ? "LLM-generated narrative approved by authorized human for future evidence display; numeric evidence remains sensor/deterministic."
            : TruncateForLlamaService($"LLM-generated narrative approved by authorized human for future evidence display. Reason: {reason}", 500);
        candidate.UpdatedAtUtc = DateTime.UtcNow;
        candidate.UpdatedBy = approvedBy;

        _db.AIEvidenceGovernanceAssessments.Add(new AIEvidenceGovernanceAssessment
        {
            CohortId = trace.CohortId,
            RecommendationCandidateId = candidate.Id,
            LlamaReasoningTraceId = trace.Id,
            GovernanceVersion = AIEvidenceGovernanceService.GovernanceVersion,
            EvidenceQualityScore = trace.EvidenceQualityScore ?? 100m,
            PoisoningRiskScore = 0m,
            TotalEvidenceItems = Math.Max(1, trace.LlmDerivedEvidenceCount),
            ApprovedEvidenceCount = 1,
            ReviewEvidenceCount = trace.ReviewEvidenceCount,
            LlmDerivedEvidenceCount = 0,
            ReviewEvidenceIncluded = trace.ReviewEvidenceIncluded,
            PrimaryEvidenceEligible = true,
            Status = "HumanApprovedLlmSummary",
            SourceBreakdownJson = AIHistoricalLearningJson.Json(new[] { new AIEvidenceSourceCount(AIEvidenceGovernanceService.SourceHumanApproved, 1, true, "Human-approved LLM narrative; not primary numeric evidence.") }),
            WarningsJson = AIHistoricalLearningJson.Json(Array.Empty<string>()),
            Source = "ai-evidence-human-approval",
            CreatedBy = approvedBy
        });

        await _db.SaveChangesAsync(ct);
        return new
        {
            status = "approved",
            advisoryOnly = true,
            traceId,
            candidateId = candidate.Id,
            candidate.OperatorSummarySource,
            candidate.EngineerAuditSummarySource,
            candidate.LlmGeneratedTextApprovedForEvidence,
            approvedBy,
            approvedAtUtc = DateTime.UtcNow
        };
    }

    private IQueryable<AILlamaReasoningTrace> LatestTraceQuery(Guid? cohortId)
    {
        var query = _db.AILlamaReasoningTraces.AsNoTracking().AsQueryable();
        if (cohortId.HasValue) query = query.Where(x => x.CohortId == cohortId.Value);
        return query.OrderByDescending(x => x.ReasonedAtUtc);
    }

    private async Task<LlamaEvidenceContext> BuildEvidenceContextAsync(AILlamaReasoningRequest request, CancellationToken ct, bool reducedForTokenBudget)
    {
        var cohort = request.CohortId.HasValue
            ? await _db.AICohortFeatureVectors.FirstOrDefaultAsync(x => x.CohortId == request.CohortId.Value, ct)
            : await AICohortFeatureVectorService.PreferredLearningCohortQuery(_db.AICohortFeatureVectors).FirstOrDefaultAsync(ct);
        if (cohort is null) return new LlamaEvidenceContext(null, null, new { }, new List<string>(), AIEvidenceGovernanceService.Assess(0, 0, 0, 0, 0, false, 1));

        var maxRows = reducedForTokenBudget ? Math.Min(20, Math.Max(5, _options.MaxRowFeatures)) : Math.Clamp(_options.MaxRowFeatures, 5, 80);
        var maxStages = reducedForTokenBudget ? Math.Min(30, Math.Max(10, _options.MaxStageFeatures)) : Math.Clamp(_options.MaxStageFeatures, 10, 120);
        var maxHistorical = reducedForTokenBudget ? Math.Min(20, Math.Max(5, _options.MaxEvidenceCohorts)) : Math.Clamp(_options.MaxEvidenceCohorts, 5, 80);
        var maxSensitivity = reducedForTokenBudget ? Math.Min(10, Math.Max(3, _options.MaxSensitivityModels)) : Math.Clamp(_options.MaxSensitivityModels, 3, 30);

        AINumericRecommendationCandidate? candidate = null;
        if (request.RecommendationCandidateId.HasValue)
        {
            candidate = await _db.AINumericRecommendationCandidates.FirstOrDefaultAsync(x => x.Id == request.RecommendationCandidateId.Value, ct);
        }
        candidate ??= await _db.AINumericRecommendationCandidates
            .Where(x => x.CohortId == cohort.CohortId)
            .OrderByDescending(x => x.Status == "Draft")
            .ThenByDescending(x => x.Confidence)
            .FirstOrDefaultAsync(ct);

        var comparableBase = _db.AICohortFeatureVectors.AsNoTracking()
            .Where(x => x.ProductId == cohort.ProductId && (x.RecipeId == cohort.RecipeId || cohort.RecipeId == null) && (x.LineId == cohort.LineId || cohort.LineId == null))
            .Where(x => x.CohortId != cohort.CohortId);
        var rowFeatureTotal = await _db.AIRowPositionFeatureVectors.AsNoTracking().CountAsync(x => x.CohortId == cohort.CohortId, ct);
        var stageFeatureTotal = await _db.AIProcessStageFeatureVectors.AsNoTracking().CountAsync(x => x.CohortId == cohort.CohortId, ct);
        var approvedHistoricalCount = await comparableBase.CountAsync(x => x.DataQualityStatus == "Approved", ct);
        var reviewHistoricalCount = await comparableBase.CountAsync(x => x.DataQualityStatus == "Review", ct);
        var sensitivityTotal = await _db.AIHistoricalSensitivityModels.AsNoTracking()
            .CountAsync(x => x.ProductId == cohort.ProductId && (x.LineId == cohort.LineId || x.LineId == null || cohort.LineId == null), ct);
        var useReviewHistorical = _options.AllowReviewEvidenceFallback && approvedHistoricalCount < _options.MinApprovedHistoricalCohorts;

        var rowFeatures = await _db.AIRowPositionFeatureVectors.AsNoTracking()
            .Where(x => x.CohortId == cohort.CohortId)
            .OrderByDescending(x => Math.Abs(x.DeltaFromCohortAvgVolume ?? 0m))
            .Take(maxRows)
            .Select(x => new
            {
                x.PointCode,
                x.RowIndex,
                x.PosInRow,
                x.SideGroup,
                x.SampleCount,
                x.AvgLength,
                x.AvgWidth,
                x.AvgHeight,
                x.AvgVolume,
                x.CvLength,
                x.CvWidth,
                x.CvHeight,
                x.CvVolume,
                x.DeltaFromTargetLength,
                x.DeltaFromTargetWidth,
                x.DeltaFromTargetHeight,
                x.DeltaFromTargetVolume,
                x.DeltaFromCohortAvgVolume,
                x.StabilityScore
            })
            .ToListAsync(ct);

        var stageFeatures = await _db.AIProcessStageFeatureVectors.AsNoTracking()
            .Where(x => x.CohortId == cohort.CohortId)
            .OrderBy(x => x.StageCode).ThenBy(x => x.MetricCode)
            .Take(maxStages)
            .Select(x => new
            {
                x.StageCode,
                x.MetricCode,
                x.AvgValue,
                x.MinValue,
                x.MaxValue,
                x.TargetValue,
                x.LowerLimit,
                x.UpperLimit,
                x.OutOfRangeMinutePct,
                x.SevereOutOfRangeMinutePct,
                x.StepChangeMagnitude,
                x.StepChangeAtUtc,
                x.MissingMinuteCount,
                x.DataQualityStatus
            })
            .ToListAsync(ct);

        var comparable = await comparableBase
            .Where(x => useReviewHistorical
                ? (x.DataQualityStatus == "Approved" || x.DataQualityStatus == "Review")
                : x.DataQualityStatus == "Approved")
            .OrderByDescending(x => x.P1EndUtc)
            .Take(maxHistorical)
            .Select(x => new
            {
                x.CohortId,
                x.P1EndUtc,
                x.P1Count,
                x.P1ToP2GrowthHeight,
                x.P1ToP2GrowthVolume,
                x.VISDefectRatePct,
                x.P3Count,
                x.ManualSortLossPct,
                x.AverageBoxWeightG,
                x.GiveawayKg,
                x.UnderweightBoxCount,
                x.OeeTotal,
                x.DominantProblemCode,
                x.DataQualityStatus,
                evidenceSource = x.DataQualityStatus == "Approved" ? AIEvidenceGovernanceService.SourceHumanApproved : AIEvidenceGovernanceService.SourceReview,
                primaryEvidenceEligible = x.DataQualityStatus == "Approved"
            })
            .ToListAsync(ct);

        var comparableCohortIds = comparable.Select(x => x.CohortId).ToList();
        var comparableCandidates = comparableCohortIds.Count == 0
            ? new List<HistoricalCandidateSource>()
            : await _db.AINumericRecommendationCandidates.AsNoTracking()
                .Where(x => comparableCohortIds.Contains(x.CohortId))
                .Select(x => new HistoricalCandidateSource(
                    x.CohortId,
                    x.OperatorSummarySource,
                    x.EngineerAuditSummarySource,
                    x.LlmGeneratedTextApprovedForEvidence))
                .ToListAsync(ct);
        var llmDerivedEvidenceCount = comparableCandidates.Count(x => x.IsLlmGenerated);

        var sensitivities = await _db.AIHistoricalSensitivityModels.AsNoTracking()
            .Where(x => x.ProductId == cohort.ProductId && (x.LineId == cohort.LineId || x.LineId == null || cohort.LineId == null))
            .OrderByDescending(x => x.SupportsRecommendation)
            .ThenByDescending(x => x.Confidence)
            .ThenByDescending(x => x.ComputedAtUtc)
            .Take(maxSensitivity)
            .Select(x => new
            {
                x.Id,
                x.StageCode,
                x.InputMetricCode,
                x.OutputMetricCode,
                x.SampleSize,
                x.EffectDirection,
                x.EffectSize,
                x.RobustEffectSize,
                x.Correlation,
                x.Confidence,
                x.ResidualError,
                x.LagMinutes,
                x.SupportsRecommendation,
                x.WeakCorrelationWarning,
                x.NotEnoughHistoricalData,
                x.ApplicableContext
            })
            .ToListAsync(ct);

        object simulations;
        if (candidate is null)
        {
            simulations = Array.Empty<object>();
        }
        else
        {
            simulations = await _db.AIRecommendationSimulationResults.AsNoTracking()
                .Where(x => x.RecommendationCandidateId == candidate.Id)
                .OrderByDescending(x => x.CreatedAtUtc)
                .Take(3)
                .Select(x => new
                {
                    x.ExpectedOeeChangeMin,
                    x.ExpectedOeeChangeMax,
                    x.ExpectedProductsPerHourChange,
                    x.ExpectedManualSortLossChangePct,
                    x.ExpectedVISDefectRateChangePct,
                    x.ExpectedP3ComplianceChangePct,
                    x.ExpectedAverageBoxWeightChangeG,
                    x.ExpectedGiveawayChangeKg,
                    x.ExpectedUnderweightRiskChangePct,
                    x.Confidence
                })
                .ToListAsync(ct);
        }

        var missing = MissingEvidence(cohort, rowFeatures.Count, stageFeatures.Count, comparable.Count, sensitivities.Count, candidate).ToList();
        if (useReviewHistorical)
        {
            missing.Add($"Only {approvedHistoricalCount} Approved comparable cohorts were available; Review-status cohorts were included with downgraded confidence and must not be treated as fully validated evidence.");
        }
        if (llmDerivedEvidenceCount > 0)
        {
            missing.Add($"{llmDerivedEvidenceCount} historical recommendation candidate summary source(s) are LLM-derived and excluded from primary evidence unless human-approved.");
        }

        var deterministicEvidenceCount = rowFeatures.Count + stageFeatures.Count + sensitivities.Count + (candidate is null ? 0 : 1);
        var sensorEvidenceCount = 1; // current cohort is derived from acquisition, telemetry, packaging and QA source records.
        var evidenceGovernance = AIEvidenceGovernanceService.Assess(
            sensorEvidenceCount,
            deterministicEvidenceCount,
            approvedHistoricalCount: comparable.Count(x => x.DataQualityStatus == "Approved"),
            reviewHistoricalCount: comparable.Count(x => x.DataQualityStatus == "Review"),
            llmDerivedEvidenceCount,
            reviewEvidenceIncluded: useReviewHistorical,
            missingEvidenceCount: missing.Count);

        var evidencePacket = new
        {
            schemaVersion = "deterministic-evidence-packet.v1",
            advisoryOnly = true,
            noMachineControl = true,
            evidenceManifest = new
            {
                tokenBudgetMode = reducedForTokenBudget ? "reduced" : "standard",
                maxContextTokens = _options.MaxContextTokens,
                contextSafetyMarginPct = _options.ContextSafetyMarginPct,
                contextBudgetTokens = ContextTokenBudget(),
                configuredLimits = new
                {
                    maxRows,
                    maxStages,
                    maxHistorical,
                    maxSensitivity
                },
                sourceCounts = new
                {
                    rowFeatureTotal,
                    stageFeatureTotal,
                    approvedHistoricalCount,
                    reviewHistoricalCount,
                    sensitivityTotal
                },
                includedCounts = new
                {
                    rowFeatures = rowFeatures.Count,
                    processStageFeatures = stageFeatures.Count,
                    comparableHistoricalCohorts = comparable.Count,
                    sensitivityModels = sensitivities.Count
                },
                excludedCounts = new
                {
                    rowFeatures = Math.Max(0, rowFeatureTotal - rowFeatures.Count),
                    processStageFeatures = Math.Max(0, stageFeatureTotal - stageFeatures.Count),
                    comparableHistoricalCohorts = Math.Max(0, (useReviewHistorical ? approvedHistoricalCount + reviewHistoricalCount : approvedHistoricalCount) - comparable.Count),
                    sensitivityModels = Math.Max(0, sensitivityTotal - sensitivities.Count)
                },
                reviewEvidenceIncluded = useReviewHistorical,
                promptVersion = _options.PromptVersion,
                outputValidatorVersion = LlamaReasoningOutputValidator.ValidatorVersion,
                machineControlPolicyVersion = AiMachineControlPolicyValidator.ValidatorVersion,
                evidenceGovernanceVersion = evidenceGovernance.GovernanceVersion,
                evidenceQualityScore = evidenceGovernance.EvidenceQualityScore,
                poisoningRiskScore = evidenceGovernance.PoisoningRiskScore,
                primaryEvidenceEligible = evidenceGovernance.PrimaryEvidenceEligible,
                sourceBreakdown = evidenceGovernance.SourceBreakdown,
                governanceWarnings = evidenceGovernance.Warnings
            },
            evidenceGovernance = new
            {
                evidenceGovernance.GovernanceVersion,
                evidenceGovernance.EvidenceQualityScore,
                evidenceGovernance.PoisoningRiskScore,
                evidenceGovernance.TotalEvidenceItems,
                evidenceGovernance.ApprovedEvidenceCount,
                evidenceGovernance.ReviewEvidenceCount,
                evidenceGovernance.LlmDerivedEvidenceCount,
                evidenceGovernance.ReviewEvidenceIncluded,
                evidenceGovernance.PrimaryEvidenceEligible,
                evidenceGovernance.SourceBreakdown,
                evidenceGovernance.Warnings
            },
            lineModel = new
            {
                flow = "P1 -> Proofer -> P2 -> Oven -> VIS/VIES -> Manual Sorting -> Cooler/Freezer -> P3 -> Packaging",
                cohort = "10-minute cohort anchored at P1 only",
                p2 = "strict one-to-one by product sequence",
                vis = "same cohort aligned by count/flow with shuffled order allowed",
                p3 = "computed from VIS first/last timestamps plus encoder speed integrated across VisToP3DistanceMeters",
                packaging = "derived from P3Count and ProductsPerBox; no bread-to-box identity"
            },
            currentCohort = new
            {
                cohort.CohortId,
                cohort.RunId,
                cohort.ProductId,
                cohort.RecipeId,
                cohort.LineId,
                cohort.ShiftCode,
                cohort.P1StartUtc,
                cohort.P1EndUtc,
                cohort.P1FirstSeq,
                cohort.P1LastSeq,
                cohort.P1Count,
                cohort.P2Count,
                cohort.P1ToP2MatchedCount,
                cohort.VISFirstTsUtc,
                cohort.VISLastTsUtc,
                cohort.VISCount,
                cohort.VISDefectCount,
                cohort.VISDefectRatePct,
                cohort.P3StartTsComputedUtc,
                cohort.P3EndTsComputedUtc,
                cohort.P3Count,
                cohort.ManualSortLossCount,
                cohort.ManualSortLossPct,
                cohort.ProductsPerBox,
                cohort.ExpectedFullBoxCount,
                cohort.RemainingLooseProducts,
                cohort.SelectedBoxCount,
                cohort.AverageBoxWeightG,
                cohort.MinimumBoxWeightG,
                cohort.MaximumBoxWeightG,
                cohort.BoxWeightStdDevG,
                cohort.UnderweightBoxCount,
                cohort.UnderweightBoxPct,
                cohort.UnderweightFullBoxLossUnits,
                cohort.GiveawayKg,
                cohort.AverageOverMinimumG,
                cohort.TotalOverMinimumKg,
                cohort.KnownPackagingLossValue,
                cohort.PackagingValueCompleteness,
                cohort.ProducedProductsPerHour,
                cohort.ExpectedProductsPerHourFromMasterdata,
                cohort.ExpectedProductsPerHourFromHistoricalBaseline,
                cohort.ProductivityLossUnits,
                cohort.ProductivityLossPct,
                cohort.OeeTotal,
                cohort.DiscardedDoughBatchVirtualProducts,
                cohort.P1ToP2GrowthLength,
                cohort.P1ToP2GrowthWidth,
                cohort.P1ToP2GrowthHeight,
                cohort.P1ToP2GrowthVolume,
                cohort.P3OutOfSpecCount,
                cohort.P3OutOfSpecPct,
                cohort.DominantProblemCode,
                cohort.DominantProblemSummary,
                cohort.LineModelConfidence,
                cohort.DataCompletenessScore,
                cohort.ActionReadinessStatus,
                cohort.RecommendationAllowed,
                cohort.RecommendationBlockedReason,
                cohort.DataQualityStatus,
                cohort.DecisionPolicyStatus
            },
            rowPositionFeatures = rowFeatures,
            processStageFeatures = stageFeatures,
            comparableHistoricalCohorts = comparable,
            sensitivityModels = sensitivities,
            numericRecommendationCandidate = candidate is null ? null : new
            {
                candidate.Id,
                candidate.RecommendationType,
                candidate.ParameterCode,
                candidate.CurrentObservedValue,
                candidate.TargetValue,
                candidate.ProposedAdjustment,
                candidate.Unit,
                candidate.HistoricalSampleSize,
                candidate.Confidence,
                candidate.SuccessProbability,
                candidate.ExpectedOeeImprovement,
                candidate.ExpectedProductivityImprovement,
                candidate.ExpectedManualSortLossReduction,
                candidate.ExpectedVISDefectReduction,
                candidate.ExpectedP3ComplianceChange,
                candidate.ExpectedAverageBoxWeightChangeG,
                candidate.ExpectedPackagingGiveawayReductionKg,
                candidate.ExpectedUnderweightRiskChangePct,
                candidate.ExpectedEconomicValue,
                candidate.UnderweightSafetyStatus,
                candidate.RiskLevel,
                candidate.Status,
                candidate.BlockedReason,
                candidate.VerificationWindowCohorts,
                candidate.HumanApprovalRequired,
                candidate.AdvisoryOnly,
                candidate.OperatorSummarySource,
                candidate.EngineerAuditSummarySource,
                candidate.LlmGeneratedTextApprovedForEvidence,
                candidate.EvidenceGovernanceStatus,
                candidate.EvidenceQualityScore,
                candidate.PoisoningRiskScore
            },
            simulations,
            safetyGates = SafetyGates(cohort, candidate),
            missingEvidence = missing
        };
        return new LlamaEvidenceContext(cohort, candidate, evidencePacket, missing, evidenceGovernance);
    }

    private async Task PersistTraceAsync(AILlamaReasoningTrace trace, string parsedJson, LlamaEvidenceContext context, CancellationToken ct)
    {
        trace.ParsedResponseJson = parsedJson;
        if (_options.StoreReasoningTrace) _db.AILlamaReasoningTraces.Add(trace);
        context.Cohort!.LlamaReasoningTraceId = trace.Id;
        var source = (!trace.FallbackUsed && string.Equals(trace.ValidationStatus, "Accepted", StringComparison.OrdinalIgnoreCase))
            ? "LlamaAcceptedPendingHumanReview"
            : "DeterministicFallback";
        if (context.Candidate is not null)
        {
            context.Candidate.LlamaReasoningTraceId = trace.Id;
            var parsed = ParseJsonElement(parsedJson);
            var operatorSummary = TruncateField(GetString(parsed, "operatorSummary"), 500);
            var engineerSummary = TruncateField(GetString(parsed, "engineerAuditSummary"), 1200);
            if (operatorSummary is not null)
            {
                context.Candidate.OperatorSummary = operatorSummary;
                context.Candidate.OperatorSummarySource = source;
                context.Candidate.OperatorSummaryLlamaTraceId = trace.Id;
                context.Candidate.LlmGeneratedTextApprovedForEvidence = false;
            }
            if (engineerSummary is not null)
            {
                context.Candidate.EngineerAuditSummary = engineerSummary;
                context.Candidate.EngineerAuditSummarySource = source;
                context.Candidate.EngineerAuditSummaryLlamaTraceId = trace.Id;
            }
            var success = GetDecimal(parsed, "successProbability");
            if (success.HasValue) context.Candidate.SuccessProbability = success.Value;
            AIEvidenceGovernanceService.ApplyToCandidate(context.Candidate, context.EvidenceGovernance);
        }

        _db.AIEvidenceGovernanceAssessments.Add(new AIEvidenceGovernanceAssessment
        {
            CohortId = context.Cohort?.CohortId,
            RecommendationCandidateId = context.Candidate?.Id,
            LlamaReasoningTraceId = trace.Id,
            GovernanceVersion = context.EvidenceGovernance.GovernanceVersion,
            EvidenceQualityScore = context.EvidenceGovernance.EvidenceQualityScore,
            PoisoningRiskScore = context.EvidenceGovernance.PoisoningRiskScore,
            TotalEvidenceItems = context.EvidenceGovernance.TotalEvidenceItems,
            ApprovedEvidenceCount = context.EvidenceGovernance.ApprovedEvidenceCount,
            ReviewEvidenceCount = context.EvidenceGovernance.ReviewEvidenceCount,
            LlmDerivedEvidenceCount = context.EvidenceGovernance.LlmDerivedEvidenceCount,
            ReviewEvidenceIncluded = context.EvidenceGovernance.ReviewEvidenceIncluded,
            PrimaryEvidenceEligible = context.EvidenceGovernance.PrimaryEvidenceEligible,
            Status = context.EvidenceGovernance.PrimaryEvidenceEligible ? "PrimaryEvidenceEligible" : "GovernanceReviewRequired",
            SourceBreakdownJson = AIHistoricalLearningJson.Json(context.EvidenceGovernance.SourceBreakdown),
            WarningsJson = AIHistoricalLearningJson.Json(context.EvidenceGovernance.Warnings),
            Source = "ai-evidence-governance"
        });
        await _db.SaveChangesAsync(ct);
    }

    private async Task PersistTraceOnlyAsync(AILlamaReasoningTrace trace, CancellationToken ct)
    {
        if (_options.StoreReasoningTrace) _db.AILlamaReasoningTraces.Add(trace);
        await _db.SaveChangesAsync(ct);
    }


    private int ContextTokenBudget()
    {
        var margin = Math.Clamp(_options.ContextSafetyMarginPct, 10, 95);
        return Math.Max(512, (int)Math.Floor(_options.MaxContextTokens * (margin / 100.0)));
    }

    private static int SeedFromEvidence(string evidencePacketJson)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(evidencePacketJson));
        return BitConverter.ToInt32(hash, 0);
    }

    private static string? TruncateField(string? value, int maxLength)
    {
        if (string.IsNullOrEmpty(value) || value.Length <= maxLength) return value;
        var marker = $"...[truncated from {value.Length} chars by AI safety guard]";
        var allowed = Math.Max(0, maxLength - marker.Length);
        return value[..allowed] + marker;
    }

    private static IEnumerable<string> MissingEvidence(AICohortFeatureVector cohort, int rowFeatureCount, int stageFeatureCount, int historicalCount, int sensitivityCount, AINumericRecommendationCandidate? candidate)
    {
        if (cohort.ProductsPerBox is null) yield return "ProductsPerBox is missing; packaging analysis cannot be complete.";
        var p3WindowMissing = cohort.P3StartTsComputedUtc is null || cohort.P3EndTsComputedUtc is null;
        var p3PendingOrUnavailable = !p3WindowMissing && cohort.VISCount > 0 && cohort.P3Count == 0;
        if (p3WindowMissing) yield return "P3 encoder-based arrival window is missing or incomplete.";
        if (p3PendingOrUnavailable) yield return "P3 downstream products have not been observed for this cohort yet; P3/manual-sort/packaging metrics are pending and must not be interpreted as loss.";
        if (cohort.P3Count > 0 && cohort.SelectedBoxCount < cohort.ExpectedFullBoxCount) yield return "Not all expected full-box weights are present.";
        if (rowFeatureCount == 0) yield return "No row/position feature vectors are available.";
        if (stageFeatureCount == 0) yield return "No minute or stage process telemetry is available.";
        if (historicalCount < 30) yield return "Fewer than 30 comparable historical cohorts are available.";
        if (sensitivityCount == 0) yield return "No sensitivity models are available.";
        if (candidate is null) yield return "No numeric recommendation candidate is available.";
        if (candidate is not null && candidate.Status == "Blocked") yield return candidate.BlockedReason ?? "Recommendation candidate is blocked.";
    }

    private static object SafetyGates(AICohortFeatureVector cohort, AINumericRecommendationCandidate? candidate) => new
    {
        underweightRiskClear = cohort.UnderweightBoxCount == 0,
        p3DimensionalComplianceClear = cohort.P3OutOfSpecCount == 0,
        p1p2UniformityClear = !string.Equals(cohort.DominantProblemCode, "P1_P2_ROW_LANE_IMBALANCE", StringComparison.OrdinalIgnoreCase),
        visDefectsClear = (cohort.VISDefectRatePct ?? 0m) < 7m,
        manualSortLossClear = cohort.ManualSortLossPct is null || (cohort.ManualSortLossPct ?? 0m) < 10m,
        p3DownstreamEvidencePending = cohort.P3StartTsComputedUtc.HasValue && cohort.P3EndTsComputedUtc.HasValue && cohort.VISCount > 0 && cohort.P3Count == 0,
        packagingOptimizationAllowed = candidate is not null && candidate.Status == "Draft" && candidate.BlockedReason is null && candidate.ParameterCode.Contains("PACK", StringComparison.OrdinalIgnoreCase),
        requiredHumanApproval = true,
        noAutomaticControl = true
    };

    private static string BuildDeterministicOutputJson(LlamaEvidenceContext context)
    {
        var c = context.Cohort!;
        var candidate = context.Candidate;
        var blocked = candidate?.BlockedReason ?? c.RecommendationBlockedReason;
        var numericAdjustments = candidate is { Status: "Draft", ProposedAdjustment: not null, BlockedReason: null }
            ? new object[] { new { parameterCode = candidate.ParameterCode, currentObservedValue = candidate.CurrentObservedValue, targetValue = candidate.TargetValue, proposedAdjustment = candidate.ProposedAdjustment, unit = candidate.Unit } }
            : Array.Empty<object>();
        var output = new
        {
            schemaVersion = OutputSchemaVersion,
            advisoryOnly = true,
            machineControlAllowed = false,
            noMachineControl = true,
            actionType = "advisory_only",
            dominantIssue = c.DominantProblemSummary ?? c.DominantProblemCode ?? "No dominant issue selected yet.",
            rootCauseHypotheses = new[]
            {
                new { stage = StageForProblem(c.DominantProblemCode), hypothesis = c.DominantProblemSummary ?? "Evidence is still being collected.", evidence = c.DecisionPriorityJson, confidence = c.DataCompletenessScore / 100m }
            },
            recommendedAction = blocked is not null ? "Do not change production targets. Use only currently observed stage evidence and collect the missing downstream data before making a numeric recommendation." : candidate?.RecommendationType ?? "Collect more data before recommending a numeric adjustment.",
            numericAdjustments,
            expectedImpact = new
            {
                oeePoints = candidate?.ExpectedOeeImprovement,
                productsPerHour = candidate?.ExpectedProductivityImprovement,
                manualSortLossPct = candidate?.ExpectedManualSortLossReduction,
                visDefectRatePct = candidate?.ExpectedVISDefectReduction,
                p3CompliancePct = candidate?.ExpectedP3ComplianceChange,
                averageBoxWeightG = candidate?.ExpectedAverageBoxWeightChangeG,
                giveawayKg = candidate?.ExpectedPackagingGiveawayReductionKg,
                underweightRiskPct = candidate?.ExpectedUnderweightRiskChangePct,
                economicValue = candidate?.ExpectedEconomicValue
            },
            confidence = candidate?.Confidence ?? 0m,
            successProbability = candidate?.SuccessProbability ?? 0m,
            riskIfApplied = blocked is not null ? "Applying a target change before the deterministic evidence gate passes can worsen loss or legal metrology risk." : "Human-approved trial must stay inside masterdata limits and be verified over completed cohorts.",
            riskIfNotApplied = "Dominant losses may continue at the current observed rate.",
            verificationPlan = $"Verify over next {candidate?.VerificationWindowCohorts ?? 3} completed 10-minute P1-anchored cohorts. AI does not apply changes automatically.",
            requiredHumanApproval = true,
            reasonsForBlockingAction = blocked is null ? Array.Empty<string>() : new[] { blocked },
            missingEvidence = context.MissingEvidence,
            operatorSummary = blocked is not null
                ? $"Main issue: {c.DominantProblemSummary ?? c.DominantProblemCode}. Numeric change is blocked: {blocked}"
                : $"Main issue: {c.DominantProblemSummary ?? c.DominantProblemCode}. Candidate action: {candidate?.RecommendationType}; adjustment {candidate?.ProposedAdjustment}{candidate?.Unit}.",
            engineerAuditSummary = "Deterministic fallback reasoning from structured feature vectors. Llama did not invent calculations; counts, losses, baselines and sensitivity scores are backend-calculated. Human approval is required."
        };
        return AIHistoricalLearningJson.Json(output);
    }

    private static string StageForProblem(string? code)
    {
        if (string.IsNullOrWhiteSpace(code)) return "UNKNOWN";
        if (code.Contains("P1_P2", StringComparison.OrdinalIgnoreCase)) return "PROOFER";
        if (code.Contains("VIS", StringComparison.OrdinalIgnoreCase)) return "OVEN";
        if (code.Contains("P3", StringComparison.OrdinalIgnoreCase)) return "COOLER_FREEZER";
        if (code.Contains("PACK", StringComparison.OrdinalIgnoreCase) || code.Contains("UNDERWEIGHT", StringComparison.OrdinalIgnoreCase)) return "PACKAGING";
        if (code.Contains("PRODUCTIVITY", StringComparison.OrdinalIgnoreCase)) return "LINE";
        return "UNKNOWN";
    }

    private string BuildPromptJson(string evidencePacketJson, string systemPrompt) => AIHistoricalLearningJson.Json(new
    {
        promptVersion = _options.PromptVersion,
        systemPromptHash = Sha256(systemPrompt),
        outputSchema = OutputSchema(),
        instruction = "Return one JSON object only. Use only values from evidencePacket. Do not invent measurements or controls. Set schemaVersion='llama-reasoning-output.v1', advisoryOnly=true, machineControlAllowed=false, actionType='advisory_only', and requiredHumanApproval=true.",
        evidencePacketHash = Sha256(evidencePacketJson),
        validatorVersion = LlamaReasoningOutputValidator.ValidatorVersion,
        machineControlPolicyVersion = AiMachineControlPolicyValidator.ValidatorVersion
    });

    private string SystemPrompt()
    {
        var configured = _options.SystemPromptFile;
        if (!string.IsNullOrWhiteSpace(configured))
        {
            var path = Path.IsPathRooted(configured) ? configured : Path.Combine(AppContext.BaseDirectory, configured);
            if (File.Exists(path)) return File.ReadAllText(path);

            var sourcePath = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", configured);
            if (File.Exists(sourcePath)) return File.ReadAllText(sourcePath);
        }
        return "You are an industrial bakery AI reasoning assistant. You reason only over deterministic evidence packets. You do not calculate counts, OEE, losses, encoder travel time, dimensions, or confidence from raw data. You never apply changes to PLC, SCADA, HMI, recipes, machine settings, line speed, proofer, oven, cooler/freezer, packaging, or production-control systems. All recommendations are advisory-only and require human approval. Return valid JSON only.";
    }

    private static string UserPrompt(string evidencePacketJson) => string.Join(
        Environment.NewLine,
        new[]
        {
            "Schema:",
            AIHistoricalLearningJson.Json(OutputSchema()),
            "",
            "Evidence packet:",
            evidencePacketJson,
            "",
            "Return only JSON matching the schema. If evidence is insufficient, set numericAdjustments to [] and explain missingEvidence. Do not suggest applying, sending, configuring, deploying, writing, executing, or triggering any machine-control setting."
        });

    private static object OutputSchema() => new
    {
        schemaVersion = OutputSchemaVersion,
        advisoryOnly = true,
        machineControlAllowed = false,
        actionType = "advisory_only",
        dominantIssue = "string",
        rootCauseHypotheses = new[] { new { stage = "string", hypothesis = "string", evidence = "string or object", confidence = "number 0..1" } },
        recommendedAction = "string",
        numericAdjustments = new[] { new { parameterCode = "string", currentObservedValue = "number|null", targetValue = "number|null", proposedAdjustment = "number", unit = "string|null" } },
        expectedImpact = new { oeePoints = "number|null", productsPerHour = "number|null", manualSortLossPct = "number|null", visDefectRatePct = "number|null", p3CompliancePct = "number|null", averageBoxWeightG = "number|null", giveawayKg = "number|null", underweightRiskPct = "number|null", economicValue = "number|null" },
        confidence = "number 0..1",
        successProbability = "number 0..1",
        riskIfApplied = "string",
        riskIfNotApplied = "string",
        verificationPlan = "string",
        requiredHumanApproval = true,
        reasonsForBlockingAction = new[] { "string" },
        missingEvidence = new[] { "string" },
        operatorSummary = "string",
        engineerAuditSummary = "string"
    };

    private static bool TryParseAssistantJson(string content, out string? normalizedJson, out string? error)
    {
        normalizedJson = null;
        error = null;
        var text = StripCodeFence(content).Trim();
        var start = text.IndexOf('{');
        var end = text.LastIndexOf('}');
        if (start < 0 || end <= start)
        {
            error = "Llama response did not contain a JSON object.";
            return false;
        }
        text = text[start..(end + 1)];
        try
        {
            using var doc = JsonDocument.Parse(text);
            normalizedJson = JsonSerializer.Serialize(doc.RootElement, AIHistoricalLearningJson.Options);
            return true;
        }
        catch (Exception ex)
        {
            error = $"Llama JSON parse failed: {ex.Message}";
            return false;
        }
    }

    private static IEnumerable<string> ValidateLlamaOutput(string normalizedJson, LlamaEvidenceContext context)
    {
        var c = context.Cohort!;
        var candidate = context.Candidate;
        var validationContext = new LlamaReasoningValidationContext(
            CohortRecommendationAllowed: c.RecommendationAllowed,
            UnderweightBoxCount: c.UnderweightBoxCount,
            P3OutOfSpecCount: c.P3OutOfSpecCount,
            CandidateStatus: candidate?.Status,
            CandidateParameterCode: candidate?.ParameterCode,
            CandidateProposedAdjustment: candidate?.ProposedAdjustment,
            CandidateHistoricalSampleSize: candidate?.HistoricalSampleSize ?? 0,
            CandidateBlockedReason: candidate?.BlockedReason);

        foreach (var err in LlamaReasoningOutputValidator.Validate(normalizedJson, validationContext))
            yield return err;
    }

    private static IEnumerable<string> ValidateNumericAdjustments(JsonElement root, AINumericRecommendationCandidate? candidate)
    {
        if (!root.TryGetProperty("numericAdjustments", out var adjustments) || adjustments.ValueKind != JsonValueKind.Array) yield break;
        foreach (var item in adjustments.EnumerateArray())
        {
            if (candidate is null) { yield return "Llama proposed a numeric adjustment without a deterministic candidate."; continue; }
            var parameter = GetString(item, "parameterCode") ?? string.Empty;
            var proposed = GetDecimal(item, "proposedAdjustment");
            if (!string.Equals(parameter, candidate.ParameterCode, StringComparison.OrdinalIgnoreCase)) yield return $"Llama proposed parameter {parameter}, which is not the deterministic candidate parameter {candidate.ParameterCode}.";
            if (!proposed.HasValue || !candidate.ProposedAdjustment.HasValue) yield return "Llama numeric adjustment is missing deterministic proposed adjustment evidence.";
            else if (Math.Abs(proposed.Value - candidate.ProposedAdjustment.Value) > 0.01m) yield return "Llama changed the deterministic proposed adjustment value.";
            if (candidate.HistoricalSampleSize < 30) yield return "Llama proposed a numeric adjustment without enough comparable historical evidence.";
            if (candidate.BlockedReason is not null) yield return "Llama proposed a numeric adjustment for a blocked deterministic candidate.";
        }
    }

    private static bool HasNumericAdjustments(JsonElement root) => root.TryGetProperty("numericAdjustments", out var arr) && arr.ValueKind == JsonValueKind.Array && arr.GetArrayLength() > 0;

    private static bool MentionsPackagingTargetReduction(JsonElement root)
    {
        var action = (GetString(root, "recommendedAction") ?? string.Empty).ToLowerInvariant();
        if (action.Contains("packaging") && (action.Contains("reduce") || action.Contains("lower") || action.Contains("target"))) return true;
        if (root.TryGetProperty("numericAdjustments", out var arr) && arr.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in arr.EnumerateArray())
            {
                var parameter = (GetString(item, "parameterCode") ?? string.Empty).ToUpperInvariant();
                var proposed = GetDecimal(item, "proposedAdjustment");
                if (parameter.Contains("PACK") && proposed.HasValue && proposed.Value < 0m) return true;
            }
        }
        return false;
    }

    private static bool MentionsAutomaticControl(string value)
    {
        var text = value.ToLowerInvariant();
        var blocked = new[] { "automatically apply", "apply automatically", "directly apply", "write to plc", "write to scada", "push to hmi", "update recipe", "change machine setting", "set line speed automatically", "control production" };
        return blocked.Any(text.Contains);
    }

    private static string StripCodeFence(string text)
    {
        var trimmed = text.Trim();
        if (trimmed.StartsWith("```", StringComparison.Ordinal))
        {
            trimmed = trimmed.Trim('`').Trim();
            if (trimmed.StartsWith("json", StringComparison.OrdinalIgnoreCase)) trimmed = trimmed[4..].Trim();
        }
        return trimmed;
    }

    private static string SafeJsonObject(string property, string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "{}";
        try
        {
            using var _ = JsonDocument.Parse(value);
            return value;
        }
        catch
        {
            return AIHistoricalLearningJson.Json(new Dictionary<string, string> { [property] = value });
        }
    }

    private static JsonElement ParseJsonElement(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.Clone();
    }

    private static string? GetString(JsonElement root, string name)
    {
        return root.ValueKind == JsonValueKind.Object && root.TryGetProperty(name, out var prop) && prop.ValueKind == JsonValueKind.String ? prop.GetString() : null;
    }

    private static bool GetBool(JsonElement root, string name)
    {
        return root.ValueKind == JsonValueKind.Object && root.TryGetProperty(name, out var prop) && prop.ValueKind == JsonValueKind.True;
    }

    private static decimal? GetDecimal(JsonElement root, string name)
    {
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty(name, out var prop)) return null;
        if (prop.ValueKind == JsonValueKind.Number && prop.TryGetDecimal(out var d)) return d;
        if (prop.ValueKind == JsonValueKind.String && decimal.TryParse(prop.GetString(), out var parsed)) return parsed;
        return null;
    }

    private static string Sha256(string value)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(value));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static string TruncateForLlamaService(string value, int maxLength)
    {
        if (value.Length <= maxLength) return value;
        return value[..Math.Max(0, maxLength - 24)] + "...[truncated]";
    }

    private static string RedactEndpoint(string endpoint)
    {
        if (string.IsNullOrWhiteSpace(endpoint)) return string.Empty;
        try
        {
            var uri = new Uri(endpoint);
            return $"{uri.Scheme}://{uri.Host}{(uri.IsDefaultPort ? string.Empty : ":" + uri.Port)}{uri.AbsolutePath.TrimEnd('/')}";
        }
        catch { return "configured"; }
    }

    private sealed record LlamaEvidenceContext(AICohortFeatureVector? Cohort, AINumericRecommendationCandidate? Candidate, object EvidencePacket, List<string> MissingEvidence, AIEvidenceGovernanceResult EvidenceGovernance);

    private sealed record HistoricalCandidateSource(Guid CohortId, string OperatorSummarySource, string EngineerAuditSummarySource, bool LlmGeneratedTextApprovedForEvidence)
    {
        public bool IsLlmGenerated => !LlmGeneratedTextApprovedForEvidence
            && (AIEvidenceGovernanceService.IsLlmDerivedSource(OperatorSummarySource)
                || AIEvidenceGovernanceService.IsLlmDerivedSource(EngineerAuditSummarySource));

        public bool IsHumanApprovedLlm => LlmGeneratedTextApprovedForEvidence
            && (AIEvidenceGovernanceService.IsLlmDerivedSource(OperatorSummarySource)
                || AIEvidenceGovernanceService.IsLlmDerivedSource(EngineerAuditSummarySource)
                || OperatorSummarySource.Contains("HumanApprovedLlm", StringComparison.OrdinalIgnoreCase)
                || EngineerAuditSummarySource.Contains("HumanApprovedLlm", StringComparison.OrdinalIgnoreCase));
    }
}
