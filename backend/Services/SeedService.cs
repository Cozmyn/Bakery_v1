using Bakery.Api.Data;
using Bakery.Api.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Bakery.Api.Services;

public static class SeedService
{
    public const string SeedAdminEmail = "admin@local";
    public const string SeedAdminPassword = "Admin";
    public const string SeedOperatorEmail = "operator@local";
    public const string SeedOperatorPassword = "Operator";

    public static async Task EnsureSeedAsync(
        AppDbContext db,
        IConfiguration configuration,
        IHostEnvironment environment,
        ILogger logger)
    {
        var options = configuration.GetSection("Seed").Get<SeedOptions>() ?? new SeedOptions();

        if (environment.IsProduction())
        {
            if (options.EnableDemoSeed)
            {
                throw new InvalidOperationException(
                    "Production startup blocked: Seed:EnableDemoSeed must never be true in Production.");
            }

            await EnsureProductionUsersAreSafeAsync(db, options, logger);
            return;
        }

        if (!environment.IsDevelopment() && !options.EnableDemoSeed)
        {
            logger.LogInformation(
                "Demo seed is disabled for environment {EnvironmentName}. No users or demo master data were seeded.",
                environment.EnvironmentName);
            return;
        }

        // Schema creation/migration is handled by DbMigrationService before seeding.

        await EnsureDemoUsersAsync(db, logger);
        await EnsureDefaultShiftCalendarAsync(db);
        await DemoProductionSeeder.EnsureAsync(db, configuration, logger);

        if (!await db.Products.AnyAsync())
        {
            var p = new Product
            {
                Code = "BREAD-001",
                Name = "Demo Bread",
                CostPerUnit = 1.20m,
                ValuePerUnit = 2.50m,
                CostPerHour = 120m,
                IdealCycleTimeSec = 2,
                TargetSpeedDefaultMps = 0.8m,
                ProofingMinMinutes = 40,
                ProofingMaxMinutes = 70,
                NominalUnitWeightG_P3 = 500m,
                VisToP3Minutes = 35,
                PublishedAtUtc = DateTime.UtcNow,
                CreatedBy = "seed",
                Source = "seed"
            };
            db.Products.Add(p);

            db.ProductDensityDefaults.Add(new ProductDensityDefaults
            {
                ProductId = p.Id,
                DensityP1_GPerCm3 = 0.75m,
                DensityP2_GPerCm3 = 0.60m,
                DensityP3_GPerCm3 = 0.55m,
                CreatedBy = "seed",
                Source = "seed"
            });


            db.ProductProcessLimits.Add(new ProductProcessLimits
            {
                ProductId = p.Id,
                ProoferTemperatureTargetC = 37m,
                ProoferTemperatureMinC = 35m,
                ProoferTemperatureMaxC = 39m,
                ProoferTimeTargetMinutes = 52m,
                ProoferTimeMinMinutes = 45m,
                ProoferTimeMaxMinutes = 60m,
                LineSpeedTargetMps = 0.82m,
                LineSpeedMinMps = 0.70m,
                LineSpeedMaxMps = 0.95m,
                ProductsPerHourTarget = 7000m,
                ProductsPerHourMin = 6200m,
                ProductsPerHourMax = 7800m,
                OvenZone1TemperatureTargetC = 183m,
                OvenZone1TemperatureMinC = 178m,
                OvenZone1TemperatureMaxC = 188m,
                OvenZone2TemperatureTargetC = 196m,
                OvenZone2TemperatureMinC = 190m,
                OvenZone2TemperatureMaxC = 202m,
                OvenZone3TemperatureTargetC = 211m,
                OvenZone3TemperatureMinC = 205m,
                OvenZone3TemperatureMaxC = 218m,
                OvenZone4TemperatureTargetC = 205m,
                OvenZone4TemperatureMinC = 198m,
                OvenZone4TemperatureMaxC = 212m,
                CoolerTemperatureTargetC = 5m,
                CoolerTemperatureMinC = 2m,
                CoolerTemperatureMaxC = 8m,
                FreezerTemperatureTargetC = -19m,
                FreezerTemperatureMinC = -22m,
                FreezerTemperatureMaxC = -16m,
                PackProductsPerBoxTarget = 24m,
                PackProductsPerBoxMin = 23m,
                PackProductsPerBoxMax = 25m,
                PackAverageWeightTargetG = 12000m,
                PackAverageWeightMinG = 11500m,
                PackAverageWeightMaxG = 12500m,
                VisToP3DistanceMeters = 100m,
                CreatedBy = "seed",
                Source = "seed"
            });

            foreach (var point in new[] { PointCode.P1, PointCode.P2, PointCode.P3 })
            {
                db.ProductTolerances.Add(new ProductTolerance
                {
                    ProductId = p.Id,
                    Point = point,
                    WidthMinMm = 60, WidthMaxMm = 85,
                    LengthMinMm = 140, LengthMaxMm = 180,
                    HeightMinMm = 45, HeightMaxMm = 70,
                    VolumeMinMm3 = 250_000, VolumeMaxMm3 = 500_000,
                    WeightMinG = 470, WeightMaxG = 530,
                    CreatedBy = "seed",
                    Source = "seed"
                });
            }

            for (int seg = 1; seg <= 4; seg++)
            {
                db.ProductSegments.Add(new ProductSegment
                {
                    ProductId = p.Id,
                    SegmentId = seg,
                    LengthM = seg switch { 1 => 12, 2 => 8, 3 => 15, _ => 10 },
                    TargetSpeedMps = 0.8m,
                    CreatedBy = "seed",
                    Source = "seed"
                });
            }

            // Recipe will be added after ingredient seed (below)
        }

        if (!await db.Ingredients.AnyAsync())
        {
            db.Ingredients.AddRange(
                new Ingredient { ItemNumber = 1001, Code = "1001", Name = "Flour", DefaultUnit = "kg", CreatedBy = "seed", Source = "seed" },
                new Ingredient { ItemNumber = 1002, Code = "1002", Name = "Water", DefaultUnit = "kg", CreatedBy = "seed", Source = "seed" },
                new Ingredient { ItemNumber = 1003, Code = "1003", Name = "Yeast", DefaultUnit = "kg", CreatedBy = "seed", Source = "seed" },
                new Ingredient { ItemNumber = 1004, Code = "1004", Name = "Salt", DefaultUnit = "kg", CreatedBy = "seed", Source = "seed" }
            );
        }

        // Ensure all products have default process setpoints/limits for simulator and alerts.
        var productsMissingProcess = await db.Products
            .Where(product => !db.ProductProcessLimits.Any(limit => limit.ProductId == product.Id))
            .ToListAsync();
        foreach (var product in productsMissingProcess)
        {
            db.ProductProcessLimits.Add(DefaultProcessLimits(product.Id));
        }

        var processLimitsToBackfill = await db.ProductProcessLimits
            .Where(limit => limit.ProoferTemperatureTargetC == null
                || limit.ProoferTimeTargetMinutes == null
                || limit.LineSpeedTargetMps == null
                || limit.ProductsPerHourTarget == null
                || limit.PackProductsPerBoxTarget == null
                || limit.PackAverageWeightTargetG == null)
            .ToListAsync();
        foreach (var limit in processLimitsToBackfill)
        {
            BackfillProcessTargets(limit);
        }

        // Ensure at least one recipe for demo product
        var demo = await db.Products.AsNoTracking().OrderBy(x => x.Code).FirstOrDefaultAsync();
        if (demo is not null)
        {
            var hasRecipe = await db.ProductRecipes.AnyAsync(x => x.ProductId == demo.Id && x.IsCurrent);
            if (!hasRecipe)
            {
                var flour = await db.Ingredients.FirstAsync(x => x.ItemNumber == 1001);
                var water = await db.Ingredients.FirstAsync(x => x.ItemNumber == 1002);
                var yeast = await db.Ingredients.FirstAsync(x => x.ItemNumber == 1003);
                var salt = await db.Ingredients.FirstAsync(x => x.ItemNumber == 1004);

                var recipe = new ProductRecipe
                {
                    ProductId = demo.Id,
                    Version = 1,
                    IsCurrent = true,
                    ProductsPerBatch = 500,
                    CreatedBy = "seed",
                    Source = "seed"
                };
                db.ProductRecipes.Add(recipe);
                db.RecipeIngredients.AddRange(
                    new RecipeIngredient { RecipeId = recipe.Id, IngredientId = flour.Id, Quantity = 50m, Unit = "kg", CreatedBy = "seed", Source = "seed" },
                    new RecipeIngredient { RecipeId = recipe.Id, IngredientId = water.Id, Quantity = 32m, Unit = "kg", CreatedBy = "seed", Source = "seed" },
                    new RecipeIngredient { RecipeId = recipe.Id, IngredientId = yeast.Id, Quantity = 0.4m, Unit = "kg", CreatedBy = "seed", Source = "seed" },
                    new RecipeIngredient { RecipeId = recipe.Id, IngredientId = salt.Id, Quantity = 0.9m, Unit = "kg", CreatedBy = "seed", Source = "seed" }
                );
            }
        }

        if (!await db.DowntimeReasons.AnyAsync())
        {
            // One-tap buttons (Operator UX)
            db.DowntimeReasons.AddRange(
                new DowntimeReason { Code = "NO_DOUGH", Label = "Waiting for dough", Category = "MATERIAL", IsOneTap = true, SortOrder = 10, CreatedBy = "seed", Source = "seed" },
                new DowntimeReason { Code = "CLEANING", Label = "Cleaning", Category = "SANITATION", IsOneTap = true, SortOrder = 20, CreatedBy = "seed", Source = "seed" },
                new DowntimeReason { Code = "CHANGEOVER", Label = "Changeover", Category = "CHANGEOVER", IsOneTap = true, SortOrder = 30, CreatedBy = "seed", Source = "seed" },
                new DowntimeReason { Code = "MAINT", Label = "Maintenance", Category = "MAINTENANCE", IsOneTap = true, SortOrder = 40, CreatedBy = "seed", Source = "seed" },
                new DowntimeReason { Code = "BLOCKAGE", Label = "Blockage/Jam", Category = "LINE", IsOneTap = true, SortOrder = 50, CreatedBy = "seed", Source = "seed" },
                new DowntimeReason { Code = "QUALITY_HOLD", Label = "Quality hold", Category = "QUALITY", IsOneTap = true, SortOrder = 60, CreatedBy = "seed", Source = "seed" },
                new DowntimeReason { Code = "OTHER", Label = "Other", Category = "GENERAL", IsOneTap = true, SortOrder = 999, CreatedBy = "seed", Source = "seed" }
            );
        }

        if (!await db.DefectTypes.AnyAsync())
        {
            // Camera defect classifications (events store codes; UI renders labels/categories).
            db.DefectTypes.AddRange(
                new DefectTypeDef { Code = "BURNED", Label = "Ars", Category = "BAKE", SeverityDefault = 3, SortOrder = 10, CreatedBy = "seed", Source = "seed" },
                new DefectTypeDef { Code = "UNDERBAKED", Label = "Necopt", Category = "BAKE", SeverityDefault = 3, SortOrder = 20, CreatedBy = "seed", Source = "seed" },
                new DefectTypeDef { Code = "TOO_DARK", Label = "Prea inchis", Category = "BAKE", SeverityDefault = 2, SortOrder = 30, CreatedBy = "seed", Source = "seed" },
                new DefectTypeDef { Code = "TOO_LIGHT", Label = "Prea deschis", Category = "BAKE", SeverityDefault = 2, SortOrder = 40, CreatedBy = "seed", Source = "seed" },

                new DefectTypeDef { Code = "NO_SCORING", Label = "Fara scoring", Category = "SURFACE", SeverityDefault = 2, SortOrder = 60, CreatedBy = "seed", Source = "seed" },
                new DefectTypeDef { Code = "CRACKED", Label = "Crapata", Category = "SHAPE", SeverityDefault = 2, SortOrder = 70, CreatedBy = "seed", Source = "seed" },
                new DefectTypeDef { Code = "DEFORMED", Label = "Deformata", Category = "SHAPE", SeverityDefault = 2, SortOrder = 80, CreatedBy = "seed", Source = "seed" },
                new DefectTypeDef { Code = "COLLAPSED", Label = "Colapsata", Category = "SHAPE", SeverityDefault = 3, SortOrder = 90, CreatedBy = "seed", Source = "seed" },
                new DefectTypeDef { Code = "TORN", Label = "Rupta", Category = "SHAPE", SeverityDefault = 2, SortOrder = 95, CreatedBy = "seed", Source = "seed" },

                new DefectTypeDef { Code = "UNEVEN_COLOR", Label = "Culoare neuniforma", Category = "SURFACE", SeverityDefault = 1, SortOrder = 110, CreatedBy = "seed", Source = "seed" },
                new DefectTypeDef { Code = "BLISTERS", Label = "Basicata", Category = "SURFACE", SeverityDefault = 1, SortOrder = 120, CreatedBy = "seed", Source = "seed" },
                new DefectTypeDef { Code = "HOLES", Label = "Gauri", Category = "SURFACE", SeverityDefault = 2, SortOrder = 130, CreatedBy = "seed", Source = "seed" },
                new DefectTypeDef { Code = "STUCK", Label = "Lipita", Category = "HANDLING", SeverityDefault = 2, SortOrder = 140, CreatedBy = "seed", Source = "seed" },

                new DefectTypeDef { Code = "CONTAMINATION", Label = "Contaminare", Category = "SAFETY", SeverityDefault = 3, SortOrder = 180, CreatedBy = "seed", Source = "seed" },
                

                new DefectTypeDef { Code = "SCORING_TOO_DEEP", Label = "Scoring prea adanc", Category = "SURFACE", SeverityDefault = 1, SortOrder = 145, CreatedBy = "seed", Source = "seed" },
                new DefectTypeDef { Code = "SCORING_TOO_SHALLOW", Label = "Scoring prea superficial", Category = "SURFACE", SeverityDefault = 1, SortOrder = 146, CreatedBy = "seed", Source = "seed" },
                new DefectTypeDef { Code = "SIDE_SPLIT", Label = "Crapata pe lateral", Category = "SHAPE", SeverityDefault = 2, SortOrder = 150, CreatedBy = "seed", Source = "seed" },
                new DefectTypeDef { Code = "BURST", Label = "Explodata", Category = "SHAPE", SeverityDefault = 2, SortOrder = 151, CreatedBy = "seed", Source = "seed" },
                new DefectTypeDef { Code = "FLAT", Label = "Prea plata", Category = "SHAPE", SeverityDefault = 2, SortOrder = 152, CreatedBy = "seed", Source = "seed" },
                new DefectTypeDef { Code = "TOO_ROUND", Label = "Prea rotunda", Category = "SHAPE", SeverityDefault = 1, SortOrder = 153, CreatedBy = "seed", Source = "seed" },
                new DefectTypeDef { Code = "STICKY_SURFACE", Label = "Suprafata lipicioasa", Category = "HANDLING", SeverityDefault = 2, SortOrder = 160, CreatedBy = "seed", Source = "seed" },
                new DefectTypeDef { Code = "DOUBLE", Label = "Dubla/Lipite", Category = "HANDLING", SeverityDefault = 2, SortOrder = 161, CreatedBy = "seed", Source = "seed" },
                new DefectTypeDef { Code = "FOREIGN_OBJECT", Label = "Corp strain", Category = "SAFETY", SeverityDefault = 3, SortOrder = 170, CreatedBy = "seed", Source = "seed" },
                new DefectTypeDef { Code = "MOLD_SPOT", Label = "Pata de mucegai", Category = "SAFETY", SeverityDefault = 3, SortOrder = 171, CreatedBy = "seed", Source = "seed" },
new DefectTypeDef { Code = "OTHER", Label = "Alt defect", Category = "OTHER", SeverityDefault = 1, SortOrder = 999, CreatedBy = "seed", Source = "seed" }
            );
        }

        await db.SaveChangesAsync();
    }


    private static async Task EnsureDemoUsersAsync(AppDbContext db, ILogger logger)
    {
        // Development/demo users are created only when missing. Existing users are never reset,
        // reactivated, or deleted by seed logic. This prevents accidental credential rollback.
        var admin = await db.Users.FirstOrDefaultAsync(x => x.Email == SeedAdminEmail);
        if (admin is null)
        {
            db.Users.Add(new User
            {
                Email = SeedAdminEmail,
                PasswordHash = PasswordService.Hash(SeedAdminPassword),
                Role = UserRole.Admin,
                IsActive = true,
                CreatedBy = "seed",
                Source = "seed"
            });
        }
        else
        {
            logger.LogInformation("Demo admin user already exists. SeedService will not reset its password or status.");
        }

        var op = await db.Users.FirstOrDefaultAsync(x => x.Email == SeedOperatorEmail);
        if (op is null)
        {
            db.Users.Add(new User
            {
                Email = SeedOperatorEmail,
                PasswordHash = PasswordService.Hash(SeedOperatorPassword),
                Role = UserRole.Operator,
                IsActive = true,
                CreatedBy = "seed",
                Source = "seed"
            });
        }
        else
        {
            logger.LogInformation("Demo operator user already exists. SeedService will not reset its password or status.");
        }
    }

    private static async Task EnsureProductionUsersAreSafeAsync(AppDbContext db, SeedOptions options, ILogger logger)
    {
        var demoAccounts = await db.Users
            .Where(x => x.Email == SeedAdminEmail || x.Email == SeedOperatorEmail)
            .Select(x => x.Email)
            .ToListAsync();

        if (demoAccounts.Count > 0)
        {
            throw new InvalidOperationException(
                "Production startup blocked: demo seed account(s) exist in the database: " +
                string.Join(", ", demoAccounts) +
                ". Remove or rotate these accounts before starting in Production.");
        }

        if (await db.Users.AnyAsync())
        {
            logger.LogInformation("Production user table already contains users. SeedService made no account changes.");
            return;
        }

        var bootstrapEmail = options.BootstrapAdminEmail?.Trim() ?? string.Empty;
        var bootstrapPassword = options.BootstrapAdminPassword ?? string.Empty;

        if (string.IsNullOrWhiteSpace(bootstrapEmail) || string.IsNullOrWhiteSpace(bootstrapPassword))
        {
            throw new InvalidOperationException(
                "Production startup blocked: no users exist. Configure Seed:BootstrapAdminEmail and " +
                "Seed:BootstrapAdminPassword for the first production start, then remove those values after login.");
        }

        ValidateProductionBootstrapAdmin(bootstrapEmail, bootstrapPassword);

        db.Users.Add(new User
        {
            Email = bootstrapEmail,
            PasswordHash = PasswordService.Hash(bootstrapPassword),
            Role = UserRole.Admin,
            IsActive = true,
            CreatedBy = "production-bootstrap",
            Source = "production-bootstrap"
        });

        await db.SaveChangesAsync();
        logger.LogWarning(
            "Created one-time production bootstrap admin {Email}. Remove Seed:BootstrapAdminPassword from the runtime environment after first login.",
            bootstrapEmail);
    }

    private static void ValidateProductionBootstrapAdmin(string email, string password)
    {
        if (email.Equals(SeedAdminEmail, StringComparison.OrdinalIgnoreCase) ||
            email.Equals(SeedOperatorEmail, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Production bootstrap admin cannot use demo seed email addresses.");
        }

        if (!email.Contains('@', StringComparison.Ordinal) || email.EndsWith("@local", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Production bootstrap admin email must be a real, non-local email address.");
        }

        if (password.Length < 14)
        {
            throw new InvalidOperationException("Production bootstrap admin password must be at least 14 characters.");
        }

        var knownUnsafePasswords = new[]
        {
            SeedAdminPassword,
            SeedOperatorPassword,
            "password",
            "Password123",
            "CHANGE_ME",
            "CHANGE_ME_SUPER_SECRET_32CHARS_MIN"
        };

        if (knownUnsafePasswords.Any(x => password.Equals(x, StringComparison.OrdinalIgnoreCase)) ||
            password.Contains("CHANGE_ME", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Production bootstrap admin password uses a known unsafe default.");
        }
    }

    private static async Task EnsureDefaultShiftCalendarAsync(AppDbContext db)
    {
        if (await db.ShiftCalendars.AnyAsync()) return;

        db.ShiftCalendars.AddRange(
            new ShiftCalendar { ShiftCode = "A", ShiftName = "Morning", StartHour = 6, StartMinute = 0, DurationMinutes = 480, SortOrder = 10, CreatedBy = "seed", Source = "seed" },
            new ShiftCalendar { ShiftCode = "B", ShiftName = "Afternoon", StartHour = 14, StartMinute = 0, DurationMinutes = 480, SortOrder = 20, CreatedBy = "seed", Source = "seed" },
            new ShiftCalendar { ShiftCode = "C", ShiftName = "Night", StartHour = 22, StartMinute = 0, DurationMinutes = 480, SortOrder = 30, CreatedBy = "seed", Source = "seed" }
        );
    }

    private static ProductProcessLimits DefaultProcessLimits(Guid productId) => new()
    {
        ProductId = productId,
        ProoferTemperatureTargetC = 37m,
        ProoferTemperatureMinC = 35m,
        ProoferTemperatureMaxC = 39m,
        ProoferTimeTargetMinutes = 52m,
        ProoferTimeMinMinutes = 45m,
        ProoferTimeMaxMinutes = 60m,
        LineSpeedTargetMps = 0.82m,
        LineSpeedMinMps = 0.70m,
        LineSpeedMaxMps = 0.95m,
        ProductsPerHourTarget = 7000m,
        ProductsPerHourMin = 6200m,
        ProductsPerHourMax = 7800m,
        OvenZone1TemperatureTargetC = 183m,
        OvenZone1TemperatureMinC = 178m,
        OvenZone1TemperatureMaxC = 188m,
        OvenZone2TemperatureTargetC = 196m,
        OvenZone2TemperatureMinC = 190m,
        OvenZone2TemperatureMaxC = 202m,
        OvenZone3TemperatureTargetC = 211m,
        OvenZone3TemperatureMinC = 205m,
        OvenZone3TemperatureMaxC = 218m,
        OvenZone4TemperatureTargetC = 205m,
        OvenZone4TemperatureMinC = 198m,
        OvenZone4TemperatureMaxC = 212m,
        CoolerTemperatureTargetC = 5m,
        CoolerTemperatureMinC = 2m,
        CoolerTemperatureMaxC = 8m,
        FreezerTemperatureTargetC = -19m,
        FreezerTemperatureMinC = -22m,
        FreezerTemperatureMaxC = -16m,
        PackProductsPerBoxTarget = 24m,
        PackProductsPerBoxMin = 23m,
        PackProductsPerBoxMax = 25m,
        PackAverageWeightTargetG = 12000m,
        PackAverageWeightMinG = 11500m,
        PackAverageWeightMaxG = 12500m,
        VisToP3DistanceMeters = 100m,
        CreatedBy = "seed",
        Source = "seed"
    };

    private static void BackfillProcessTargets(ProductProcessLimits x)
    {
        static decimal? Mid(decimal? target, decimal? min, decimal? max, decimal fallback)
        {
            if (target is not null) return target;
            if (min is not null && max is not null) return (min.Value + max.Value) / 2m;
            if (min is not null) return min.Value;
            if (max is not null) return max.Value;
            return fallback;
        }

        x.ProoferTemperatureTargetC = Mid(x.ProoferTemperatureTargetC, x.ProoferTemperatureMinC, x.ProoferTemperatureMaxC, 37m);
        x.ProoferTimeTargetMinutes = Mid(x.ProoferTimeTargetMinutes, x.ProoferTimeMinMinutes, x.ProoferTimeMaxMinutes, 52m);
        x.LineSpeedTargetMps = Mid(x.LineSpeedTargetMps, x.LineSpeedMinMps, x.LineSpeedMaxMps, 0.82m);
        x.ProductsPerHourTarget = Mid(x.ProductsPerHourTarget, x.ProductsPerHourMin, x.ProductsPerHourMax, 7000m);
        x.OvenZone1TemperatureTargetC = Mid(x.OvenZone1TemperatureTargetC, x.OvenZone1TemperatureMinC, x.OvenZone1TemperatureMaxC, 183m);
        x.OvenZone2TemperatureTargetC = Mid(x.OvenZone2TemperatureTargetC, x.OvenZone2TemperatureMinC, x.OvenZone2TemperatureMaxC, 196m);
        x.OvenZone3TemperatureTargetC = Mid(x.OvenZone3TemperatureTargetC, x.OvenZone3TemperatureMinC, x.OvenZone3TemperatureMaxC, 211m);
        x.OvenZone4TemperatureTargetC = Mid(x.OvenZone4TemperatureTargetC, x.OvenZone4TemperatureMinC, x.OvenZone4TemperatureMaxC, 205m);
        x.CoolerTemperatureTargetC = Mid(x.CoolerTemperatureTargetC, x.CoolerTemperatureMinC, x.CoolerTemperatureMaxC, 5m);
        x.FreezerTemperatureTargetC = Mid(x.FreezerTemperatureTargetC, x.FreezerTemperatureMinC, x.FreezerTemperatureMaxC, -19m);
        x.PackProductsPerBoxTarget = Mid(x.PackProductsPerBoxTarget, x.PackProductsPerBoxMin, x.PackProductsPerBoxMax, 24m);
        x.PackAverageWeightTargetG = Mid(x.PackAverageWeightTargetG, x.PackAverageWeightMinG, x.PackAverageWeightMaxG, 12000m);
        x.VisToP3DistanceMeters ??= 100m;
        x.UpdatedAtUtc = DateTime.UtcNow;
        x.UpdatedBy = "seed";
        x.Source = "seed";
        x.DataStamp = Guid.NewGuid().ToString("N");
    }

}

public sealed class SeedOptions
{
    public bool EnableDemoSeed { get; set; }

    public string? BootstrapAdminEmail { get; set; }

    public string? BootstrapAdminPassword { get; set; }
}
