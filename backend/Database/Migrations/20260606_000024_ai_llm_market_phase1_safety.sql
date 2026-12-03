-- AI/LLM Market Phase 1 safety hardening metadata.
-- Adds prompt/version/hash/budget evidence so each LLM reasoning trace can be audited
-- without exposing prompts through normal operator APIs.
ALTER TABLE "AI_LlamaReasoningTraces"
    ADD COLUMN IF NOT EXISTS "PromptVersion" varchar(120) NOT NULL DEFAULT 'ai_llama_system_prompt.v2',
    ADD COLUMN IF NOT EXISTS "ValidatorVersion" varchar(80) NOT NULL DEFAULT 'llama-reasoning-output-validator.v2',
    ADD COLUMN IF NOT EXISTS "SystemPromptHash" varchar(128),
    ADD COLUMN IF NOT EXISTS "EvidencePacketHash" varchar(128),
    ADD COLUMN IF NOT EXISTS "ContextBudgetTokens" integer,
    ADD COLUMN IF NOT EXISTS "EvidenceReducedForTokenBudget" boolean NOT NULL DEFAULT false;

CREATE INDEX IF NOT EXISTS "IX_AI_LlamaReasoningTraces_PromptVersion_ReasonedAtUtc"
    ON "AI_LlamaReasoningTraces" ("PromptVersion", "ReasonedAtUtc" DESC);

CREATE INDEX IF NOT EXISTS "IX_AI_LlamaReasoningTraces_EvidencePacketHash"
    ON "AI_LlamaReasoningTraces" ("EvidencePacketHash");
