DROP INDEX IF EXISTS "IX_AI_LlamaReasoningTraces_EvidencePacketHash";
DROP INDEX IF EXISTS "IX_AI_LlamaReasoningTraces_PromptVersion_ReasonedAtUtc";
ALTER TABLE "AI_LlamaReasoningTraces"
    DROP COLUMN IF EXISTS "EvidenceReducedForTokenBudget",
    DROP COLUMN IF EXISTS "ContextBudgetTokens",
    DROP COLUMN IF EXISTS "EvidencePacketHash",
    DROP COLUMN IF EXISTS "SystemPromptHash",
    DROP COLUMN IF EXISTS "ValidatorVersion",
    DROP COLUMN IF EXISTS "PromptVersion";
