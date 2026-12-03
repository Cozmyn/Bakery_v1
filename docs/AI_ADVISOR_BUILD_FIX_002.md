# AI Advisor Build/Startup Fix 002

## Issue

The backend container built successfully but crashed during startup migrations with:

```text
System.FormatException: Input string was not in a correct format.
Failure to parse near offset ... Expected an ASCII digit.
...
Microsoft.EntityFrameworkCore.RelationalDatabaseFacadeExtensions.ExecuteSqlRawAsync
Bakery.Api.Services.DbMigrationService.ApplyAsync(...)
```

## Cause

`DbMigrationService` executed `AIAdvisorSchemaSql.Sql` with `ExecuteSqlRawAsync`.
EF raw SQL execution treats `{...}` as string-format placeholders. The AI Advisor schema includes PostgreSQL `jsonb` defaults such as `'{}'::jsonb`, which caused EF/string formatting to try to parse braces as format placeholders.

## Fix

Before passing the AI Advisor schema string to `ExecuteSqlRawAsync`, the migration now escapes curly braces:

```csharp
var aiAdvisorSchemaSql = AIAdvisorSchemaSql.Sql.Replace("{", "{{").Replace("}", "}}");
await db.Database.ExecuteSqlRawAsync(aiAdvisorSchemaSql);
```

This preserves the final SQL sent to PostgreSQL while preventing the .NET format parser from crashing.

## Scope

This fix only affects startup schema creation for AI Advisor tables. It does not change AI behavior, machine-control permissions, or advisory-only limitations.
