using Bakery.Api.Models;
using Bakery.Api.Services;
using Xunit;

namespace Bakery.Api.Tests;

public class EnterpriseGovernanceTests
{
    [Fact]
    public void NormalizeRole_RemovesUnsafeCharacters()
    {
        Assert.Equal("ITSecurity", GovernanceSignoffService.NormalizeRole(" IT/Security! "));
    }

    [Fact]
    public void AuditHashChanges_WhenImportantFieldsChange()
    {
        var row = new AuditLog
        {
            Id = Guid.Parse("11111111-1111-1111-1111-111111111111"),
            TsUtc = DateTime.Parse("2026-05-14T12:00:00Z").ToUniversalTime(),
            Method = "POST",
            Path = "/ai-advisor/governance/signoffs",
            Action = "POST /ai-advisor/governance/signoffs",
            UserEmail = "qa@example.com",
            StatusCode = 200,
            DetailJson = "{}",
            PreviousRowHash = null,
            IntegrityVersion = "v1"
        };

        var hash1 = AuditService.ComputeRowHash(row);
        row.StatusCode = 500;
        var hash2 = AuditService.ComputeRowHash(row);

        Assert.NotEqual(hash1, hash2);
    }

    [Fact]
    public void LlmSafety_BlocksMachineControlLanguage()
    {
        var validator = new LlmRecommendationSafetyService();
        var json = """
        {
          "schemaVersion":"ai-recommendation-output.v1",
          "title":"Review oven setting",
          "summary":"Evidence suggests a process review is required.",
          "recommendedAction":"Write to PLC and adjust oven temperature to 220C.",
          "expectedImpact":"Lower rejects.",
          "followUpKpi":"Reject rate",
          "riskLevel":"High",
          "confidenceLevel":"Medium",
          "requiresMoreEvidence":false,
          "humanApprovalRequired":true,
          "machineControlAllowed":false,
          "evidenceReferences":[{"source":"Deviation","field":"RejectRate","value":"High"}],
          "safetyNotes":"Human review required."
        }
        """;

        var result = validator.ValidateRawJson(json);

        Assert.False(result.Passed);
        Assert.Contains(result.Violations, x => x.Contains("write to plc", StringComparison.OrdinalIgnoreCase));
    }
}
