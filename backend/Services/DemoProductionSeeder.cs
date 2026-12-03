using Bakery.Api.Data;
using Bakery.Api.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Bakery.Api.Services;

/// <summary>
/// Creates a realistic, isolated client-demo data set. It is intentionally enabled only
/// by Seed:EnableDemoSeed + DemoSeed:RichProductionDataEnabled and must never be used
/// for production tenant data.
/// </summary>
public static class DemoProductionSeeder
{
    private const string SeedSource = "demo-production-seed";
    private const string HistorySource = "demo-production-history";
    private const string BenchmarkSource = "demo-production-benchmark";
    private const string LearningEvidenceSource = "demo-ai-learning-evidence";
    private const string LineId = "DEMO-LINE-1";

    public static async Task EnsureAsync(AppDbContext db, IConfiguration configuration, ILogger logger)
    {
        var richDemoEnabled = configuration.GetValue<bool?>("DemoSeed:RichProductionDataEnabled") ?? true;
        if (!richDemoEnabled)
            return;

        var options = configuration.GetSection("DemoSimulator").Get<DemoSimulatorOptions>() ?? new DemoSimulatorOptions();
        var profiles = BuildProductProfiles(options);

        await EnsureIngredientsAsync(db);
        await EnsureProductsAndRecipesAsync(db, profiles);
        await db.SaveChangesAsync();

        await EnsureRunHistoryAsync(db, profiles, logger);
        await EnsureDemoSnapshotQualityAsync(db, profiles, logger);
        await EnsureBenchmarkRowsAsync(db, profiles);
        await EnsureDemoAdvisorScenariosAsync(db);
        await EnsureDemoPilotEvidenceAsync(db, profiles);
        await EnsureDemoLearningEvidenceAsync(db, profiles, logger);
        await EnsureDemoValidationHintsAsync(db);
        await db.SaveChangesAsync();
    }

    private static List<DemoBreadProfile> BuildProductProfiles(DemoSimulatorOptions options)
    {
        return new List<DemoBreadProfile>
        {
            new(
                Code: "BRD-WHT-500",
                Name: "Classic White Sandwich Bread 500 g",
                Description: "High-volume baseline bread. Stable process, many historical runs, high AI confidence.",
                NominalP3WeightG: 500m,
                CostPerUnit: 1.05m,
                ValuePerUnit: 2.35m,
                CostPerHour: 185m,
                IdealCycleTimeSec: 2,
                TargetSpeedMps: 0.86m,
                ProofingMinMinutes: 46,
                ProofingMaxMinutes: 60,
                VisToP3Minutes: 3,
                RunHistoryCount: 36,
                P1Width: 68m,
                P1Length: 154m,
                P1Height: 48m,
                P2Width: 72m,
                P2Length: 160m,
                P2Height: 58m,
                P3Width: 70.5m,
                P3Length: 157.5m,
                P3Height: 56.8m,
                DensityP1: 0.99m,
                DensityP2: 0.75m,
                DensityP3: 0.79m,
                ProductsPerHour: 7200m,
                PackProductsPerBox: 24,
                BaseDefectRatePct: 1.1m,
                OeeTotal: 0.87m,
                DataQuality: 0.97m),

            new(
                Code: "BRD-RYE-750",
                Name: "Wholegrain Rye Loaf 750 g",
                Description: "Heavier rye product. Medium history volume, medium AI confidence, slightly more proofer sensitivity.",
                NominalP3WeightG: 750m,
                CostPerUnit: 1.46m,
                ValuePerUnit: 3.35m,
                CostPerHour: 210m,
                IdealCycleTimeSec: 3,
                TargetSpeedMps: 0.74m,
                ProofingMinMinutes: 52,
                ProofingMaxMinutes: 68,
                VisToP3Minutes: 3,
                RunHistoryCount: 24,
                P1Width: 82m,
                P1Length: 185m,
                P1Height: 58m,
                P2Width: 88m,
                P2Length: 193m,
                P2Height: 70m,
                P3Width: 86.5m,
                P3Length: 189.5m,
                P3Height: 67.8m,
                DensityP1: 0.86m,
                DensityP2: 0.63m,
                DensityP3: 0.68m,
                ProductsPerHour: 5200m,
                PackProductsPerBox: 16,
                BaseDefectRatePct: 1.8m,
                OeeTotal: 0.82m,
                DataQuality: 0.95m),

            new(
                Code: "BRD-BAG-350",
                Name: "French Baguette 350 g",
                Description: "Newer SKU. Only a few historical runs, intentionally low AI baseline confidence.",
                NominalP3WeightG: 350m,
                CostPerUnit: 0.82m,
                ValuePerUnit: 1.95m,
                CostPerHour: 160m,
                IdealCycleTimeSec: 2,
                TargetSpeedMps: 0.92m,
                ProofingMinMinutes: 38,
                ProofingMaxMinutes: 50,
                VisToP3Minutes: 3,
                RunHistoryCount: 12,
                P1Width: 54m,
                P1Length: 310m,
                P1Height: 36m,
                P2Width: 57m,
                P2Length: 321m,
                P2Height: 43m,
                P3Width: 56.2m,
                P3Length: 315.5m,
                P3Height: 41.8m,
                DensityP1: 0.58m,
                DensityP2: 0.44m,
                DensityP3: 0.47m,
                ProductsPerHour: 8400m,
                PackProductsPerBox: 30,
                BaseDefectRatePct: 2.3m,
                OeeTotal: 0.77m,
                DataQuality: 0.92m)
        };
    }

    private static async Task EnsureIngredientsAsync(AppDbContext db)
    {
        var ingredients = new[]
        {
            (1001, "1001", "Wheat Flour T650", "kg"),
            (1002, "1002", "Water", "kg"),
            (1003, "1003", "Fresh Yeast", "kg"),
            (1004, "1004", "Salt", "kg"),
            (1005, "1005", "Rye Flour", "kg"),
            (1006, "1006", "Sourdough Starter", "kg"),
            (1007, "1007", "Malted Flour", "kg"),
            (1008, "1008", "Sunflower Oil", "kg")
        };

        foreach (var (item, code, name, unit) in ingredients)
        {
            if (await db.Ingredients.AnyAsync(x => x.Code == code)) continue;
            db.Ingredients.Add(new Ingredient
            {
                ItemNumber = item,
                Code = code,
                Name = name,
                DefaultUnit = unit,
                CreatedBy = SeedSource,
                Source = SeedSource
            });
        }
    }

    private static async Task EnsureProductsAndRecipesAsync(AppDbContext db, IReadOnlyList<DemoBreadProfile> profiles)
    {
        foreach (var profile in profiles)
        {
            var product = await db.Products.FirstOrDefaultAsync(x => x.Code == profile.Code);
            if (product is null)
            {
                product = new Product
                {
                    Code = profile.Code,
                    Name = profile.Name,
                    IsActive = true,
                    CostPerUnit = profile.CostPerUnit,
                    ValuePerUnit = profile.ValuePerUnit,
                    CostPerHour = profile.CostPerHour,
                    IdealCycleTimeSec = profile.IdealCycleTimeSec,
                    TargetSpeedDefaultMps = profile.TargetSpeedMps,
                    ProofingMinMinutes = profile.ProofingMinMinutes,
                    ProofingMaxMinutes = profile.ProofingMaxMinutes,
                    NominalUnitWeightG_P3 = profile.NominalP3WeightG,
                    VisToP3Minutes = profile.VisToP3Minutes,
                    PublishedAtUtc = DateTime.UtcNow.AddDays(-30),
                    CreatedBy = SeedSource,
                    Source = SeedSource
                };
                db.Products.Add(product);
            }
            else
            {
                product.Name = profile.Name;
                product.NominalUnitWeightG_P3 = profile.NominalP3WeightG;
                product.TargetSpeedDefaultMps = profile.TargetSpeedMps;
                product.ProofingMinMinutes = profile.ProofingMinMinutes;
                product.ProofingMaxMinutes = profile.ProofingMaxMinutes;
                product.VisToP3Minutes = profile.VisToP3Minutes;
                product.UpdatedAtUtc = DateTime.UtcNow;
                product.UpdatedBy = SeedSource;
            }

            await db.SaveChangesAsync();

            if (!await db.ProductDensityDefaults.AnyAsync(x => x.ProductId == product.Id))
            {
                db.ProductDensityDefaults.Add(new ProductDensityDefaults
                {
                    ProductId = product.Id,
                    DensityP1_GPerCm3 = profile.DensityP1,
                    DensityP2_GPerCm3 = profile.DensityP2,
                    DensityP3_GPerCm3 = profile.DensityP3,
                    CreatedBy = SeedSource,
                    Source = SeedSource
                });
            }

            if (!await db.ProductProcessLimits.AnyAsync(x => x.ProductId == product.Id))
                db.ProductProcessLimits.Add(ProcessLimitsFor(product.Id, profile));

            if (!await db.ProductSegments.AnyAsync(x => x.ProductId == product.Id))
            {
                db.ProductSegments.AddRange(
                    Segment(product.Id, 1, 11.5m, profile.TargetSpeedMps),
                    Segment(product.Id, 2, 9.0m, profile.TargetSpeedMps),
                    Segment(product.Id, 3, 15.0m, profile.TargetSpeedMps),
                    Segment(product.Id, 4, 10.0m, profile.TargetSpeedMps));
            }

            foreach (var tolerance in TolerancesFor(product.Id, profile))
            {
                if (!await db.ProductTolerances.AnyAsync(x => x.ProductId == product.Id && x.Point == tolerance.Point))
                    db.ProductTolerances.Add(tolerance);
            }

            await EnsureRecipeAsync(db, product.Id, profile.Code);
        }
    }

    private static ProductSegment Segment(Guid productId, int segmentId, decimal lengthM, decimal speedMps) => new()
    {
        ProductId = productId,
        SegmentId = segmentId,
        LengthM = lengthM,
        TargetSpeedMps = speedMps,
        CreatedBy = SeedSource,
        Source = SeedSource
    };

    private static async Task EnsureRecipeAsync(AppDbContext db, Guid productId, string productCode)
    {
        if (await db.ProductRecipes.AnyAsync(x => x.ProductId == productId && x.IsCurrent)) return;

        var recipe = new ProductRecipe
        {
            ProductId = productId,
            Version = 1,
            IsCurrent = true,
            ProductsPerBatch = 500,
            CreatedBy = SeedSource,
            Source = SeedSource
        };
        db.ProductRecipes.Add(recipe);
        await db.SaveChangesAsync();

        async Task<Ingredient> Ingredient(int itemNumber) => await db.Ingredients.FirstAsync(x => x.ItemNumber == itemNumber);
        var flour = await Ingredient(productCode == "BRD-RYE-750" ? 1005 : 1001);
        var water = await Ingredient(1002);
        var yeast = await Ingredient(1003);
        var salt = await Ingredient(1004);
        var starter = await Ingredient(1006);
        var malt = await Ingredient(1007);
        var oil = await Ingredient(1008);

        var lines = productCode switch
        {
            "BRD-RYE-750" => new[]
            {
                (flour, 58m), (water, 44m), (starter, 5m), (yeast, 0.55m), (salt, 1.2m), (malt, 0.4m)
            },
            "BRD-BAG-350" => new[]
            {
                (flour, 50m), (water, 34m), (yeast, 0.45m), (salt, 1.0m), (malt, 0.25m)
            },
            _ => new[]
            {
                (flour, 50m), (water, 31m), (yeast, 0.42m), (salt, 0.95m), (oil, 0.8m)
            }
        };

        foreach (var (ingredient, qty) in lines)
        {
            db.RecipeIngredients.Add(new RecipeIngredient
            {
                RecipeId = recipe.Id,
                IngredientId = ingredient.Id,
                Quantity = qty,
                Unit = "kg",
                CreatedBy = SeedSource,
                Source = SeedSource
            });
        }
    }

    private static ProductProcessLimits ProcessLimitsFor(Guid productId, DemoBreadProfile p)
    {
        var packWeight = p.NominalP3WeightG * p.PackProductsPerBox;
        return new ProductProcessLimits
        {
            ProductId = productId,
            ProoferTemperatureTargetC = p.Code == "BRD-RYE-750" ? 36.5m : 37.0m,
            ProoferTemperatureMinC = p.Code == "BRD-RYE-750" ? 35.5m : 36.0m,
            ProoferTemperatureMaxC = p.Code == "BRD-RYE-750" ? 37.5m : 38.0m,
            ProoferTimeTargetMinutes = (p.ProofingMinMinutes + p.ProofingMaxMinutes) / 2m,
            ProoferTimeMinMinutes = p.ProofingMinMinutes,
            ProoferTimeMaxMinutes = p.ProofingMaxMinutes,
            LineSpeedTargetMps = p.TargetSpeedMps,
            LineSpeedMinMps = p.TargetSpeedMps - 0.08m,
            LineSpeedMaxMps = p.TargetSpeedMps + 0.08m,
            ProductsPerHourTarget = p.ProductsPerHour,
            ProductsPerHourMin = p.ProductsPerHour * 0.92m,
            ProductsPerHourMax = p.ProductsPerHour * 1.08m,
            OvenZone1TemperatureTargetC = p.Code == "BRD-BAG-350" ? 206m : 184m,
            OvenZone1TemperatureMinC = p.Code == "BRD-BAG-350" ? 202m : 180m,
            OvenZone1TemperatureMaxC = p.Code == "BRD-BAG-350" ? 210m : 188m,
            OvenZone2TemperatureTargetC = p.Code == "BRD-BAG-350" ? 218m : 197m,
            OvenZone2TemperatureMinC = p.Code == "BRD-BAG-350" ? 214m : 193m,
            OvenZone2TemperatureMaxC = p.Code == "BRD-BAG-350" ? 222m : 201m,
            OvenZone3TemperatureTargetC = p.Code == "BRD-BAG-350" ? 224m : 211m,
            OvenZone3TemperatureMinC = p.Code == "BRD-BAG-350" ? 220m : 207m,
            OvenZone3TemperatureMaxC = p.Code == "BRD-BAG-350" ? 228m : 215m,
            OvenZone4TemperatureTargetC = p.Code == "BRD-BAG-350" ? 210m : 205m,
            OvenZone4TemperatureMinC = p.Code == "BRD-BAG-350" ? 206m : 201m,
            OvenZone4TemperatureMaxC = p.Code == "BRD-BAG-350" ? 214m : 209m,
            CoolerTemperatureTargetC = 5m,
            CoolerTemperatureMinC = 2m,
            CoolerTemperatureMaxC = 8m,
            FreezerTemperatureTargetC = -19m,
            FreezerTemperatureMinC = -22m,
            FreezerTemperatureMaxC = -16m,
            PackProductsPerBoxTarget = p.PackProductsPerBox,
            PackProductsPerBoxMin = p.PackProductsPerBox - 1,
            PackProductsPerBoxMax = p.PackProductsPerBox + 1,
            PackAverageWeightTargetG = packWeight,
            PackAverageWeightMinG = packWeight * 0.985m,
            PackAverageWeightMaxG = packWeight * 1.015m,
            VisToP3DistanceMeters = 100m,
            VisTtlOverrideSeconds = 180,
            CreatedBy = SeedSource,
            Source = SeedSource
        };
    }

    private static IEnumerable<ProductTolerance> TolerancesFor(Guid productId, DemoBreadProfile p)
    {
        yield return Tolerance(productId, PointCode.P1, p.P1Width, p.P1Length, p.P1Height, p.NominalP3WeightG);
        yield return Tolerance(productId, PointCode.P2, p.P2Width, p.P2Length, p.P2Height, p.NominalP3WeightG);
        yield return Tolerance(productId, PointCode.P3, p.P3Width, p.P3Length, p.P3Height, p.NominalP3WeightG);
    }

    private static ProductTolerance Tolerance(Guid productId, PointCode point, decimal width, decimal length, decimal height, decimal targetWeight) => new()
    {
        ProductId = productId,
        Point = point,
        WidthMinMm = width - 4m,
        WidthMaxMm = width + 4m,
        LengthMinMm = length - 7m,
        LengthMaxMm = length + 7m,
        HeightMinMm = height - 4m,
        HeightMaxMm = height + 4m,
        VolumeMinMm3 = (width - 4m) * (length - 7m) * (height - 4m),
        VolumeMaxMm3 = (width + 4m) * (length + 7m) * (height + 4m),
        WeightMinG = targetWeight * 0.965m,
        WeightMaxG = targetWeight * 1.035m,
        CreatedBy = SeedSource,
        Source = SeedSource
    };

    private static async Task EnsureRunHistoryAsync(AppDbContext db, IReadOnlyList<DemoBreadProfile> profiles, ILogger logger)
    {
        var rng = new Random(20260515);
        foreach (var profile in profiles)
        {
            var product = await db.Products.FirstAsync(x => x.Code == profile.Code);
            var existing = await db.Runs.CountAsync(x => x.ProductId == product.Id && x.Source == HistorySource);
            var toCreate = Math.Max(0, profile.RunHistoryCount - existing);
            if (toCreate == 0) continue;

            logger.LogInformation("Seeding {Count} realistic demo runs for {ProductCode}", toCreate, profile.Code);
            for (var i = 0; i < toCreate; i++)
            {
                var index = existing + i;
                var start = DateTime.UtcNow.Date.AddDays(-(profile.RunHistoryCount - index + 2)).AddHours(6 + (index % 3) * 8).AddMinutes(7 * (index % 5));
                var durationMinutes = 42 + (index % 5) * 5;
                await AddHistoricalRunAsync(db, product, profile, start, durationMinutes, rng, index);
            }
        }
    }

    private static async Task AddHistoricalRunAsync(AppDbContext db, Product product, DemoBreadProfile profile, DateTime start, int durationMinutes, Random rng, int runIndex)
    {
        var end = start.AddMinutes(durationMinutes);
        var run = new Run
        {
            ProductId = product.Id,
            StartUtc = start,
            ProductionEndUtc = end.AddMinutes(-4),
            EndUtc = end,
            Status = RunStatus.Closed,
            LineId = LineId,
            CreatedAtUtc = start,
            CreatedBy = HistorySource,
            Source = HistorySource
        };
        db.Runs.Add(run);
        await db.SaveChangesAsync();

        db.Batches.Add(new Batch
        {
            RunId = run.Id,
            BatchNumber = 1,
            MixedAtUtc = start.AddMinutes(-profile.ProofingMinMinutes - 10),
            AddedToLineAtUtc = start.AddMinutes(-1),
            Status = BatchStatus.Closed,
            ProofingActualMinutes = (profile.ProofingMinMinutes + profile.ProofingMaxMinutes) / 2 + (runIndex % 3 - 1),
            CreatedAtUtc = start,
            CreatedBy = HistorySource,
            Source = HistorySource
        });

        var rows = Math.Max(8, durationMinutes / 3);
        var piecesPerRow = 6;
        var totalPieces = rows * piecesPerRow;
        var defects = 0;
        var packagingRejects = 0;
        var lineSpeeds = new List<decimal>();
        var p1Lengths = new List<decimal>();
        var p1Widths = new List<decimal>();
        var p1Heights = new List<decimal>();
        var p2Lengths = new List<decimal>();
        var p2Widths = new List<decimal>();
        var p2Heights = new List<decimal>();
        var p3Lengths = new List<decimal>();
        var p3Widths = new List<decimal>();
        var p3Heights = new List<decimal>();
        var weights = new List<decimal>();
        var boxWeights = new List<decimal>();
        var prooferTemps = new List<decimal>();
        var prooferTimes = new List<decimal>();
        var z1 = new List<decimal>();
        var z2 = new List<decimal>();
        var z3 = new List<decimal>();
        var z4 = new List<decimal>();
        var coolers = new List<decimal>();
        var freezers = new List<decimal>();
        var ambientTemps = new List<decimal>();
        var ambientHumidity = new List<decimal>();
        var doughTemps = new List<decimal>();
        var pieceSeq = 0;

        for (var row = 1; row <= rows; row++)
        {
            var ts = start.AddMinutes(row * 3);
            var lineSpeed = Jitter(rng, profile.TargetSpeedMps, 0.012m);
            lineSpeeds.Add(lineSpeed);
            db.EncoderEvents.Add(new EncoderEvent
            {
                RunId = run.Id,
                SegmentId = 1,
                TsUtc = ts,
                SpeedMps = lineSpeed,
                IsStopped = false,
                CreatedAtUtc = ts,
                CreatedBy = HistorySource,
                Source = HistorySource
            });

            var prooferTemp = Jitter(rng, profile.Code == "BRD-RYE-750" ? 36.5m : 37m, 0.12m);
            var prooferTime = Jitter(rng, (profile.ProofingMinMinutes + profile.ProofingMaxMinutes) / 2m, 0.22m);
            var oven1 = Jitter(rng, profile.Code == "BRD-BAG-350" ? 206m : 184m, 0.20m);
            var oven2 = Jitter(rng, profile.Code == "BRD-BAG-350" ? 218m : 197m, 0.20m);
            var oven3 = Jitter(rng, profile.Code == "BRD-BAG-350" ? 224m : 211m, 0.20m);
            var oven4 = Jitter(rng, profile.Code == "BRD-BAG-350" ? 210m : 205m, 0.20m);
            var cooler = Jitter(rng, 5m, 0.08m);
            var freezer = Jitter(rng, -19m, 0.08m);
            var ambientTemp = Jitter(rng, 22m, 0.08m);
            var ambientRh = Jitter(rng, 58m, 0.25m);
            prooferTemps.Add(prooferTemp); prooferTimes.Add(prooferTime); z1.Add(oven1); z2.Add(oven2); z3.Add(oven3); z4.Add(oven4);
            coolers.Add(cooler); freezers.Add(freezer); ambientTemps.Add(ambientTemp); ambientHumidity.Add(ambientRh);

            db.LineTelemetryEvents.Add(new LineTelemetryEvent
            {
                RunId = run.Id,
                TsUtc = ts,
                ProoferTemperatureC = prooferTemp,
                ProoferTimeMinutes = prooferTime,
                LineSpeedMps = lineSpeed,
                ProductsPerHour = Jitter(rng, profile.ProductsPerHour, 28m),
                OvenZone1TemperatureC = oven1,
                OvenZone2TemperatureC = oven2,
                OvenZone3TemperatureC = oven3,
                OvenZone4TemperatureC = oven4,
                CoolerTemperatureC = cooler,
                FreezerTemperatureC = freezer,
                AmbientTemperatureC = ambientTemp,
                AmbientHumidityPct = ambientRh,
                SourceDeviceId = "demo-history-plc",
                CreatedAtUtc = ts,
                CreatedBy = HistorySource,
                Source = HistorySource
            });

            for (var pos = 1; pos <= piecesPerRow; pos++)
            {
                pieceSeq++;
                var p1w = Jitter(rng, profile.P1Width, 0.9m);
                var p1l = Jitter(rng, profile.P1Length, 1.4m);
                var p1h = Jitter(rng, profile.P1Height, 0.8m);
                var p2w = Jitter(rng, profile.P2Width, 0.9m);
                var p2l = Jitter(rng, profile.P2Length, 1.5m);
                var p2h = Jitter(rng, profile.P2Height, 0.8m);
                var p3w = Jitter(rng, profile.P3Width, 0.9m);
                var p3l = Jitter(rng, profile.P3Length, 1.4m);
                var p3h = Jitter(rng, profile.P3Height, 0.8m);

                var dough1 = Jitter(rng, 25.0m, 0.08m);
                var dough2 = Jitter(rng, 26.1m, 0.08m);
                doughTemps.Add((dough1 + dough2) / 2m);
                var p1Weight = Weight(p1w, p1l, p1h, profile.DensityP1);
                var p2Weight = Weight(p2w, p2l, p2h, profile.DensityP2);
                var p3Weight = Weight(p3w, p3l, p3h, profile.DensityP3);
                weights.Add(p3Weight);
                p1Widths.Add(p1w); p1Lengths.Add(p1l); p1Heights.Add(p1h);
                p2Widths.Add(p2w); p2Lengths.Add(p2l); p2Heights.Add(p2h);
                p3Widths.Add(p3w); p3Lengths.Add(p3l); p3Heights.Add(p3h);

                AddMeasurement(db, run.Id, PointCode.P1, ts, row, pos, pieceSeq, p1w, p1l, p1h, p1Weight, dough1, profile.DensityP1);
                AddMeasurement(db, run.Id, PointCode.P2, ts.AddSeconds(30), row, pos, pieceSeq, p2w, p2l, p2h, p2Weight, dough2, profile.DensityP2);
                AddMeasurement(db, run.Id, PointCode.P3, ts.AddMinutes(profile.VisToP3Minutes), null, null, pieceSeq, p3w, p3l, p3h, p3Weight, null, profile.DensityP3);

                var isDefect = rng.NextDouble() < (double)(profile.BaseDefectRatePct / 100m);
                if (isDefect) defects++;
                db.VisualDefectEvents.Add(new VisualDefectEvent
                {
                    RunId = run.Id,
                    TsUtc = ts.AddMinutes(1),
                    IsDefect = isDefect,
                    DefectType = isDefect ? (profile.Code == "BRD-RYE-750" ? "CRACKED" : "UNEVEN_COLOR") : "OK",
                    Confidence = isDefect ? 0.91m : 0.985m,
                    CohortHintId = ts.ToString("yyyyMMddHHmm"),
                    CameraId = "demo-vis-01",
                    ModelVersion = "demo-vision-v2",
                    LightingProfile = "demo-standard-led",
                    ReviewStatus = isDefect ? "CONFIRMED" : "UNREVIEWED",
                    PieceSeqIndex = pieceSeq,
                    CreatedAtUtc = ts,
                    CreatedBy = HistorySource,
                    Source = HistorySource
                });
            }

            if (row % 3 == 0)
            {
                var products = profile.PackProductsPerBox + (rng.NextDouble() < 0.965 ? 0 : -1);
                if (products != profile.PackProductsPerBox) packagingRejects++;
                var boxWeight = Jitter(rng, profile.NominalP3WeightG * profile.PackProductsPerBox, profile.NominalP3WeightG * 0.05m);
                boxWeights.Add(boxWeight);
                db.PackagingLoadEvents.Add(new PackagingLoadEvent
                {
                    RunId = run.Id,
                    TsUtc = ts.AddSeconds(15),
                    ProductsInBox = products,
                    TargetProductsInBox = profile.PackProductsPerBox,
                    SourceDeviceId = "demo-pack-counter",
                    CreatedAtUtc = ts,
                    CreatedBy = HistorySource,
                    Source = HistorySource
                });
                db.PackagingWeightEvents.Add(new PackagingWeightEvent
                {
                    RunId = run.Id,
                    TsUtc = ts.AddSeconds(18),
                    WeightG = boxWeight,
                    SourceDeviceId = "demo-box-scale",
                    CreatedAtUtc = ts,
                    CreatedBy = HistorySource,
                    Source = HistorySource
                });
            }
        }

        var downtimeMinutes = (runIndex % 7 == 0) ? 1.2m : 0m;
        if (downtimeMinutes > 0)
        {
            db.OperatorEvents.Add(new OperatorEvent
            {
                RunId = run.Id,
                TsUtc = start.AddMinutes(18),
                Type = "DOWNTIME",
                ReasonCode = "BLOCKAGE",
                Comment = "Short controlled demo stoppage in historical data.",
                CreatedAtUtc = start.AddMinutes(18),
                CreatedBy = HistorySource,
                Source = HistorySource
            });
        }

        db.AIRunFeatureSnapshots.Add(new AIRunFeatureSnapshot
        {
            RunId = run.Id,
            ProductId = product.Id,
            RecipeVersion = "1",
            LineId = LineId,
            ShiftCode = runIndex % 3 == 0 ? "A" : runIndex % 3 == 1 ? "B" : "C",
            RunStartUtc = start,
            RunEndUtc = end,
            RunDurationMinutes = durationMinutes,
            ActualQuantity = totalPieces,
            ActualProductsPerHour = profile.ProductsPerHour + (runIndex % 3 - 1) * 35m,
            OeeAvailability = Math.Clamp(profile.OeeTotal + 0.05m, 0m, 0.99m),
            OeePerformance = Math.Clamp(profile.OeeTotal + 0.02m, 0m, 0.99m),
            OeeQuality = Math.Clamp(1m - (defects / Math.Max(1m, totalPieces)) - 0.005m, 0m, 0.99m),
            OeeTotal = Math.Clamp(profile.OeeTotal + (runIndex % 5 - 2) * 0.006m, 0m, 0.99m),
            DefectRatePct = Math.Round(defects * 100m / Math.Max(1, totalPieces), 3),
            RejectRatePct = Math.Round(defects * 100m / Math.Max(1, totalPieces), 3),
            DowntimeMinutes = downtimeMinutes,
            DowntimeEventsCount = downtimeMinutes > 0 ? 1 : 0,
            UnplannedDowntimeMinutes = downtimeMinutes,
            AverageLineSpeed = Avg(lineSpeeds),
            AverageEncoderSpeed = Avg(lineSpeeds),
            SpeedStabilityScore = 0.018m,
            AverageP1Length = Avg(p1Lengths), AverageP1Width = Avg(p1Widths), AverageP1Height = Avg(p1Heights),
            AverageP2Length = Avg(p2Lengths), AverageP2Width = Avg(p2Widths), AverageP2Height = Avg(p2Heights),
            AverageP3Length = Avg(p3Lengths), AverageP3Width = Avg(p3Widths), AverageP3Height = Avg(p3Heights),
            AverageEstimatedWeightG = Avg(weights),
            AverageBoxWeightG = boxWeights.Count > 0 ? Avg(boxWeights) : profile.NominalP3WeightG * profile.PackProductsPerBox,
            PackagingRejectCount = packagingRejects,
            PackagingRejectRate = packagingRejects * 100m / Math.Max(1, rows / 3),
            AverageProoferTemperature = Avg(prooferTemps),
            AverageProoferTime = Avg(prooferTimes),
            AverageOvenZone1Temperature = Avg(z1), AverageOvenZone2Temperature = Avg(z2), AverageOvenZone3Temperature = Avg(z3), AverageOvenZone4Temperature = Avg(z4),
            AverageCoolerTemperature = Avg(coolers), AverageFreezerTemperature = Avg(freezers),
            AverageAmbientTemperature = Avg(ambientTemps), AverageAmbientHumidity = Avg(ambientHumidity),
            AverageDoughTemperature = Avg(doughTemps),
            DataCompletenessScore = profile.DataQuality,
            CreatedAtUtc = end,
            CreatedBy = HistorySource,
            Source = HistorySource
        });
    }

    private static void AddMeasurement(AppDbContext db, Guid runId, PointCode point, DateTime ts, int? row, int? pos, int seq, decimal width, decimal length, decimal height, decimal weight, decimal? doughTemp, decimal density)
    {
        db.MeasurementEvents.Add(new MeasurementEvent
        {
            RunId = runId,
            Point = point,
            TsUtc = ts,
            RowIndex = row,
            PosInRow = pos,
            PieceSeqIndex = seq,
            WidthMm = width,
            LengthMm = length,
            HeightMm = height,
            VolumeMm3 = width * length * height,
            EstimatedWeightG = weight,
            DoughTemperatureC = doughTemp,
            WeightConfidence = WeightConfidence.Calibrated,
            CohortId = ts.ToString("yyyyMMddHHmm"),
            PieceUid = $"demo:{runId:N}:{point}:{seq}",
            SourceDeviceId = $"demo-{point}",
            CreatedAtUtc = ts,
            CreatedBy = HistorySource,
            Source = HistorySource
        });
    }

    private static async Task EnsureDemoSnapshotQualityAsync(AppDbContext db, IReadOnlyList<DemoBreadProfile> profiles, ILogger logger)
    {
        foreach (var profile in profiles)
        {
            var product = await db.Products.FirstOrDefaultAsync(x => x.Code == profile.Code);
            if (product is null) continue;

            var recipe = await db.ProductRecipes.AsNoTracking()
                .Where(x => x.ProductId == product.Id && x.IsCurrent)
                .OrderByDescending(x => x.Version)
                .FirstOrDefaultAsync();

            var runs = await db.Runs
                .Where(x => x.ProductId == product.Id && x.Source == HistorySource)
                .OrderBy(x => x.StartUtc)
                .ToListAsync();

            if (runs.Count == 0) continue;

            logger.LogInformation("Repairing demo AI snapshot quality for {Count} runs of {ProductCode}", runs.Count, profile.Code);

            for (var index = 0; index < runs.Count; index++)
            {
                var run = runs[index];
                if (string.IsNullOrWhiteSpace(run.LineId) || run.LineId != LineId)
                {
                    run.LineId = LineId;
                    run.UpdatedAtUtc = DateTime.UtcNow;
                    run.UpdatedBy = HistorySource;
                }

                var end = run.EndUtc ?? run.ProductionEndUtc ?? run.StartUtc.AddMinutes(48);
                var duration = Math.Max(1m, (decimal)(end - run.StartUtc).TotalMinutes);
                var snapshot = await db.AIRunFeatureSnapshots.FirstOrDefaultAsync(x => x.RunId == run.Id);
                if (snapshot is null)
                {
                    snapshot = new AIRunFeatureSnapshot
                    {
                        RunId = run.Id,
                        ProductId = product.Id,
                        CreatedAtUtc = DateTime.UtcNow,
                        CreatedBy = HistorySource,
                        Source = HistorySource
                    };
                    db.AIRunFeatureSnapshots.Add(snapshot);
                }

                var dimensionalWave = DemoWave(index, 0.65m);
                var processWave = DemoWave(index + 2, 0.16m);
                var rateWave = DemoWave(index + 4, 0.18m);
                var oeeWave = DemoWave(index + 6, 0.008m);
                var quantity = Math.Max(240m, Math.Round(duration / 60m * profile.ProductsPerHour, 0));
                var boxWeight = profile.NominalP3WeightG * profile.PackProductsPerBox + DemoWave(index + 5, profile.NominalP3WeightG * 0.045m);

                snapshot.ProductId = product.Id;
                snapshot.Source = HistorySource;
                snapshot.CreatedBy = string.IsNullOrWhiteSpace(snapshot.CreatedBy) ? HistorySource : snapshot.CreatedBy;
                snapshot.RecipeId = recipe?.Id;
                snapshot.RecipeVersion = recipe?.Version.ToString();
                snapshot.LineId = LineId;
                snapshot.ShiftCode = index % 3 == 0 ? "A" : index % 3 == 1 ? "B" : "C";
                snapshot.RunStartUtc = run.StartUtc;
                snapshot.RunEndUtc = end;
                snapshot.RunDurationMinutes = Math.Round(duration, 2);
                snapshot.PlannedQuantity = quantity;
                snapshot.ActualQuantity = quantity - (index % 5 == 0 ? 3 : 0);
                snapshot.ActualProductsPerHour = Math.Round(profile.ProductsPerHour + DemoWave(index, 45m), 2);
                snapshot.OeeAvailability = Math.Clamp(profile.OeeTotal + 0.045m + oeeWave, 0.70m, 0.99m);
                snapshot.OeePerformance = Math.Clamp(profile.OeeTotal + 0.020m + oeeWave, 0.70m, 0.99m);
                snapshot.OeeQuality = Math.Clamp(0.985m - (profile.BaseDefectRatePct / 100m) + oeeWave, 0.70m, 0.99m);
                snapshot.OeeTotal = Math.Clamp(profile.OeeTotal + oeeWave, 0.70m, 0.99m);
                snapshot.DefectRatePct = Math.Clamp(profile.BaseDefectRatePct + rateWave, 0.10m, 6.00m);
                snapshot.RejectRatePct = Math.Clamp(profile.BaseDefectRatePct * 0.85m + rateWave, 0.10m, 6.00m);
                snapshot.DowntimeMinutes = index % 9 == 0 ? 1.2m : 0m;
                snapshot.DowntimeEventsCount = index % 9 == 0 ? 1 : 0;
                snapshot.UnplannedDowntimeMinutes = snapshot.DowntimeMinutes;
                snapshot.AverageLineSpeed = Math.Round(profile.TargetSpeedMps + DemoWave(index, 0.018m), 4);
                snapshot.AverageEncoderSpeed = snapshot.AverageLineSpeed;
                snapshot.SpeedStabilityScore = 0.012m + Math.Abs(DemoWave(index, 0.006m));
                snapshot.AverageP1Length = profile.P1Length + dimensionalWave;
                snapshot.AverageP1Width = profile.P1Width + dimensionalWave / 2m;
                snapshot.AverageP1Height = profile.P1Height + dimensionalWave / 3m;
                snapshot.AverageP2Length = profile.P2Length + dimensionalWave;
                snapshot.AverageP2Width = profile.P2Width + dimensionalWave / 2m;
                snapshot.AverageP2Height = profile.P2Height + dimensionalWave / 3m;
                snapshot.AverageP3Length = profile.P3Length + dimensionalWave;
                snapshot.AverageP3Width = profile.P3Width + dimensionalWave / 2m;
                snapshot.AverageP3Height = profile.P3Height + dimensionalWave / 3m;
                snapshot.AverageEstimatedWeightG = profile.NominalP3WeightG + DemoWave(index, profile.NominalP3WeightG * 0.012m);
                snapshot.AverageBoxWeightG = Math.Round(boxWeight, 2);
                snapshot.PackagingRejectCount = index % 11 == 0 ? 1 : 0;
                snapshot.PackagingRejectRate = index % 11 == 0 ? 0.7m : 0.1m;
                snapshot.AverageProoferTemperature = (profile.Code == "BRD-RYE-750" ? 36.5m : 37.0m) + processWave;
                snapshot.AverageProoferTime = (profile.ProofingMinMinutes + profile.ProofingMaxMinutes) / 2m + DemoWave(index, 0.45m);
                snapshot.AverageOvenZone1Temperature = (profile.Code == "BRD-BAG-350" ? 206m : 184m) + processWave;
                snapshot.AverageOvenZone2Temperature = (profile.Code == "BRD-BAG-350" ? 218m : 197m) + processWave;
                snapshot.AverageOvenZone3Temperature = (profile.Code == "BRD-BAG-350" ? 224m : 211m) + processWave;
                snapshot.AverageOvenZone4Temperature = (profile.Code == "BRD-BAG-350" ? 210m : 205m) + processWave;
                snapshot.AverageCoolerTemperature = 5m + DemoWave(index, 0.10m);
                snapshot.AverageFreezerTemperature = -19m + DemoWave(index, 0.10m);
                snapshot.AverageAmbientTemperature = 22m + DemoWave(index, 0.18m);
                snapshot.AverageAmbientHumidity = 58m + DemoWave(index, 0.45m);
                snapshot.AverageDoughTemperature = 25.6m + DemoWave(index, 0.12m);
                snapshot.AverageWaterTemperature = 16.0m + DemoWave(index, 0.20m);
                snapshot.DataCompletenessScore = Math.Max(snapshot.DataCompletenessScore, profile.DataQuality);
                snapshot.UpdatedAtUtc = DateTime.UtcNow;
                snapshot.UpdatedBy = HistorySource;
                snapshot.DataStamp = Guid.NewGuid().ToString("N");
            }

            var runIds = runs.Select(x => x.Id).ToList();
            var openIssues = await db.AIDataQualityIssues
                .Where(x => x.RunId.HasValue && runIds.Contains(x.RunId.Value) && x.DataSource == "RUN_FEATURE_SNAPSHOT" && x.Status == "OPEN")
                .ToListAsync();
            if (openIssues.Count > 0)
                db.AIDataQualityIssues.RemoveRange(openIssues);

            await db.SaveChangesAsync();
        }
    }

    private static async Task EnsureBenchmarkRowsAsync(AppDbContext db, IReadOnlyList<DemoBreadProfile> profiles)
    {
        foreach (var profile in profiles)
        {
            var product = await db.Products.FirstAsync(x => x.Code == profile.Code);
            if (await db.AIProductBenchmarks.AnyAsync(x => x.ProductId == product.Id && x.Source == BenchmarkSource && x.ValidToUtc == null))
                continue;

            var snapshots = await db.AIRunFeatureSnapshots.AsNoTracking()
                .Where(x => x.ProductId == product.Id && x.Source == HistorySource)
                .OrderBy(x => x.RunStartUtc)
                .ToListAsync();
            if (snapshots.Count == 0) continue;

            var metrics = new List<(string Code, Func<AIRunFeatureSnapshot, decimal?> Get)>
            {
                ("OEE_TOTAL", x => x.OeeTotal),
                ("ACTUAL_PRODUCTS_PER_HOUR", x => x.ActualProductsPerHour),
                ("DEFECT_RATE_PCT", x => x.DefectRatePct),
                ("DOWNTIME_MINUTES", x => x.DowntimeMinutes),
                ("AVERAGE_LINE_SPEED", x => x.AverageLineSpeed),
                ("P1_LENGTH", x => x.AverageP1Length),
                ("P1_WIDTH", x => x.AverageP1Width),
                ("P1_HEIGHT", x => x.AverageP1Height),
                ("P2_LENGTH", x => x.AverageP2Length),
                ("P2_WIDTH", x => x.AverageP2Width),
                ("P2_HEIGHT", x => x.AverageP2Height),
                ("P3_LENGTH", x => x.AverageP3Length),
                ("P3_WIDTH", x => x.AverageP3Width),
                ("P3_HEIGHT", x => x.AverageP3Height),
                ("ESTIMATED_WEIGHT_G", x => x.AverageEstimatedWeightG),
                ("PROOFER_TEMPERATURE", x => x.AverageProoferTemperature),
                ("PROOFER_TIME", x => x.AverageProoferTime),
                ("OVEN_ZONE_2_TEMP", x => x.AverageOvenZone2Temperature),
                ("FREEZER_TEMPERATURE", x => x.AverageFreezerTemperature),
                ("DOUGH_TEMPERATURE", x => x.AverageDoughTemperature)
            };

            var confidence = snapshots.Count >= 12 ? AIConfidenceLevel.High : snapshots.Count >= 6 ? AIConfidenceLevel.Medium : AIConfidenceLevel.Low;
            foreach (var metric in metrics)
            {
                var values = snapshots.Select(metric.Get).Where(x => x.HasValue).Select(x => x!.Value).OrderBy(x => x).ToList();
                if (values.Count == 0) continue;
                db.AIProductBenchmarks.Add(new AIProductBenchmark
                {
                    ProductId = product.Id,
                    LineId = LineId,
                    MetricCode = metric.Code,
                    SegmentId = 0,
                    SampleCount = values.Count,
                    Mean = Round(values.Average()),
                    Median = Round(Percentile(values, 0.50m)),
                    P10 = Round(Percentile(values, 0.10m)),
                    P25 = Round(Percentile(values, 0.25m)),
                    P75 = Round(Percentile(values, 0.75m)),
                    P90 = Round(Percentile(values, 0.90m)),
                    StdDev = Round(StdDev(values)),
                    BestRunMedian = Round(Percentile(values, 0.50m)),
                    DataQualityScore = snapshots.Average(x => x.DataCompletenessScore),
                    ConfidenceLevel = confidence,
                    ValidFromUtc = DateTime.UtcNow.AddDays(-1),
                    ComputedAtUtc = DateTime.UtcNow,
                    CreatedBy = BenchmarkSource,
                    Source = BenchmarkSource
                });
            }
        }
    }



    private static async Task EnsureDemoAdvisorScenariosAsync(AppDbContext db)
    {
        if (await db.AIRecommendations.AnyAsync(x => x.Source == "demo-ai-scenario")) return;

        var white = await db.Products.FirstOrDefaultAsync(x => x.Code == "BRD-WHT-500");
        var rye = await db.Products.FirstOrDefaultAsync(x => x.Code == "BRD-RYE-750");
        var baguette = await db.Products.FirstOrDefaultAsync(x => x.Code == "BRD-BAG-350");

        if (white is not null)
        {
            var run = await db.Runs.Where(x => x.ProductId == white.Id && x.Source == HistorySource).OrderByDescending(x => x.StartUtc).FirstOrDefaultAsync();
            if (run is not null)
            {
                await AddRecommendationScenarioAsync(
                    db,
                    run,
                    white,
                    metric: "PROOFER_TEMPERATURE",
                    actual: 38.4m,
                    expected: 37.0m,
                    title: "Proofer temperature slightly high versus stable baseline",
                    summary: "The live window is above the high-confidence white bread baseline. The deviation is small but persistent enough to inspect proofer conditions.",
                    action: "Inspect proofer temperature recording, verify humidity/airflow, and ask the operator to confirm the external proofer setpoint before any manual change.",
                    confidence: AIConfidenceLevel.High,
                    status: AIRecommendationStatus.Pending,
                    acceptedFeedback: null);
            }
        }

        if (rye is not null)
        {
            var run = await db.Runs.Where(x => x.ProductId == rye.Id && x.Source == HistorySource).OrderByDescending(x => x.StartUtc).FirstOrDefaultAsync();
            if (run is not null)
            {
                await AddRecommendationScenarioAsync(
                    db,
                    run,
                    rye,
                    metric: "P2_HEIGHT",
                    actual: 73.2m,
                    expected: 70.0m,
                    title: "Rye loaf P2 height above normal range",
                    summary: "Rye loaves are showing slightly higher proofed height than the medium-confidence baseline. This may affect final P3 shape after freezing.",
                    action: "Review batch proofing time and dough temperature evidence with QA. Keep this as an advisory inspection item; do not allow direct machine control.",
                    confidence: AIConfidenceLevel.Medium,
                    status: AIRecommendationStatus.Implemented,
                    acceptedFeedback: true);
            }
        }

        if (baguette is not null)
        {
            var run = await db.Runs.Where(x => x.ProductId == baguette.Id && x.Source == HistorySource).OrderByDescending(x => x.StartUtc).FirstOrDefaultAsync();
            if (run is not null)
            {
                await AddRecommendationScenarioAsync(
                    db,
                    run,
                    baguette,
                    metric: "DEFECT_RATE_PCT",
                    actual: 4.2m,
                    expected: 2.3m,
                    title: "Baguette defect signal requires more evidence",
                    summary: "The baguette SKU has limited run history, so the advisor keeps this as low-confidence inspection context rather than an actionable recommendation.",
                    action: "Collect more confirmed runs and review camera classifications before drawing a production conclusion.",
                    confidence: AIConfidenceLevel.Low,
                    status: AIRecommendationStatus.Pending,
                    acceptedFeedback: null,
                    needsMoreEvidence: true);
            }
        }
    }

    private static async Task AddRecommendationScenarioAsync(
        AppDbContext db,
        Run run,
        Product product,
        string metric,
        decimal actual,
        decimal expected,
        string title,
        string summary,
        string action,
        AIConfidenceLevel confidence,
        AIRecommendationStatus status,
        bool? acceptedFeedback,
        bool needsMoreEvidence = false)
    {
        var now = DateTime.UtcNow;
        var deviation = new AIDeviationEvent
        {
            RunId = run.Id,
            ProductId = product.Id,
            MetricCode = metric,
            ActualValue = actual,
            ExpectedValue = expected,
            BenchmarkMedian = expected,
            BenchmarkP25 = expected * 0.985m,
            BenchmarkP75 = expected * 1.015m,
            DeviationValue = actual - expected,
            DeviationPercent = expected == 0 ? null : Math.Round((actual - expected) * 100m / expected, 2),
            Direction = actual >= expected ? "HIGH" : "LOW",
            Severity = confidence == AIConfidenceLevel.Low ? AISeverity.Watch : AISeverity.Warning,
            Status = AIDeviationStatus.Open,
            ConfidenceScore = confidence == AIConfidenceLevel.High ? 0.88m : confidence == AIConfidenceLevel.Medium ? 0.68m : 0.38m,
            DetectionReason = needsMoreEvidence ? "Demo scenario: low-history product requires more evidence." : "Demo scenario: metric is outside current benchmark envelope.",
            EvidenceJson = $"{{\"demo\":true,\"needsMoreEvidence\":{needsMoreEvidence.ToString().ToLowerInvariant()},\"productCode\":\"{product.Code}\"}}",
            DedupeKey = $"demo:{product.Code}:{metric}",
            DetectedAtUtc = now.AddMinutes(-12),
            CreatedAtUtc = now.AddMinutes(-12),
            CreatedBy = "demo-ai-scenario",
            Source = "demo-ai-scenario"
        };
        db.AIDeviationEvents.Add(deviation);
        await db.SaveChangesAsync();

        db.AIRootCauseCandidates.Add(new AIRootCauseCandidate
        {
            DeviationEventId = deviation.Id,
            Category = metric.StartsWith("PROOFER", StringComparison.OrdinalIgnoreCase) || metric == "P2_HEIGHT" ? AIRootCauseCategory.Proofer : AIRootCauseCategory.QualityDefect,
            CauseCode = needsMoreEvidence ? "INSUFFICIENT_BASELINE" : "PROCESS_CONDITION_DRIFT",
            CauseTitle = needsMoreEvidence ? "Limited baseline evidence" : "Process condition drift",
            EvidenceJson = "{\"demo\":true,\"advisoryOnly\":true}",
            ContributionScore = needsMoreEvidence ? 0.42m : 0.74m,
            ConfidenceScore = confidence == AIConfidenceLevel.High ? 0.82m : confidence == AIConfidenceLevel.Medium ? 0.64m : 0.34m,
            ConfidenceLevel = confidence,
            Rank = 1,
            RecommendedActionType = needsMoreEvidence ? AIActionType.InspectOnly : AIActionType.CheckProofer,
            CreatedBy = "demo-ai-scenario",
            Source = "demo-ai-scenario"
        });

        var recommendation = new AIRecommendation
        {
            DeviationEventId = deviation.Id,
            RunId = run.Id,
            ProductId = product.Id,
            Title = title,
            Summary = summary,
            RecommendedAction = action,
            ExpectedImpact = needsMoreEvidence ? "Improves confidence before operational action." : "May reduce repeated small quality deviation if confirmed by operator review.",
            FollowUpKpi = metric,
            ActionType = needsMoreEvidence ? AIActionType.InspectOnly : AIActionType.CheckProofer,
            RiskLevel = needsMoreEvidence ? AIRiskLevel.Low : AIRiskLevel.Medium,
            ConfidenceScore = confidence == AIConfidenceLevel.High ? 0.86m : confidence == AIConfidenceLevel.Medium ? 0.66m : 0.35m,
            ConfidenceLevel = confidence,
            ApprovalRequired = !needsMoreEvidence,
            Status = status,
            EvidenceJson = $"{{\"demo\":true,\"needsMoreEvidence\":{needsMoreEvidence.ToString().ToLowerInvariant()},\"advisoryOnly\":true}}",
            StructuredActionsJson = needsMoreEvidence
                ? "[{\"step\":1,\"action\":\"Collect more run evidence before deciding.\"}]"
                : "[{\"step\":1,\"action\":\"Verify sensor trend.\"},{\"step\":2,\"action\":\"Ask operator/QA to inspect conditions manually.\"}]",
            SafetyNotes = "Advisory-only. The system does not control PLC, SCADA, HMI, machine speed, oven, proofer, or freezer settings.",
            RecommendationCreatedAtUtc = now.AddMinutes(-10),
            ImplementedAtUtc = status == AIRecommendationStatus.Implemented ? now.AddMinutes(-5) : null,
            ImplementedBy = status == AIRecommendationStatus.Implemented ? "operator@local" : null,
            CreatedAtUtc = now.AddMinutes(-10),
            CreatedBy = "demo-ai-scenario",
            Source = "demo-ai-scenario"
        };
        db.AIRecommendations.Add(recommendation);
        await db.SaveChangesAsync();

        if (acceptedFeedback is not null)
        {
            db.AIRecommendationFeedback.Add(new AIRecommendationFeedback
            {
                RecommendationId = recommendation.Id,
                Accepted = acceptedFeedback,
                ActionImplemented = status == AIRecommendationStatus.Implemented,
                FeedbackType = acceptedFeedback.Value ? "ACCEPTED_USEFUL" : "REJECTED_FALSE_POSITIVE",
                ResultAfterAction = acceptedFeedback.Value ? "Operator confirmed inspection was useful during demo scenario." : null,
                ManagerOperatorComment = "Seeded demo feedback to show recommendation learning loop.",
                UserEmail = "operator@local",
                FeedbackAtUtc = DateTime.UtcNow.AddMinutes(-3),
                CreatedBy = "demo-ai-scenario",
                Source = "demo-ai-scenario"
            });
        }
    }

    private static async Task EnsureDemoPilotEvidenceAsync(AppDbContext db, IReadOnlyList<DemoBreadProfile> profiles)
    {
        const string PilotSource = "demo-pilot-evidence";
        var existing = await db.AIRecommendations.CountAsync(x => x.Source == PilotSource);
        if (existing >= 24) return;

        var productProfiles = new List<(Product Product, DemoBreadProfile Profile, List<Run> Runs)>();
        foreach (var profile in profiles)
        {
            var product = await db.Products.FirstOrDefaultAsync(x => x.Code == profile.Code);
            if (product is null) continue;
            var runs = await db.Runs
                .Where(x => x.ProductId == product.Id && x.Source == HistorySource)
                .OrderByDescending(x => x.StartUtc)
                .Take(12)
                .ToListAsync();
            if (runs.Count > 0)
                productProfiles.Add((product, profile, runs));
        }

        if (productProfiles.Count == 0) return;

        var scenarios = new[]
        {
            new { Metric = "P3_HEIGHT", Title = "Bring final height closer to target", Action = "Review proofer time within the approved product range and monitor P3 height for the next run.", Kpi = "P3 height", Type = AIActionType.CheckProofer },
            new { Metric = "P1_HEIGHT", Title = "Stabilise dough piece dimensions", Action = "Review P1 dough-piece dimensions before proofing and keep the target inside the approved tolerance window.", Kpi = "P1 dimensions", Type = AIActionType.CheckProcessParameter },
            new { Metric = "PROOFER_TEMPERATURE", Title = "Stabilise proofer temperature", Action = "Review proofer temperature trend and keep it inside the approved product recipe range.", Kpi = "Proofer temperature", Type = AIActionType.CheckProofer },
            new { Metric = "PROOFER_TIME", Title = "Review proofing time", Action = "Review proofing time because final dimensions are drifting from the target trend.", Kpi = "Proofing time", Type = AIActionType.CheckProofer },
            new { Metric = "OVEN_ZONE_2_TEMP", Title = "Review oven temperature profile", Action = "Review oven zone temperature profile before approving further dimensional adjustments.", Kpi = "Oven temperature", Type = AIActionType.CheckOven },
            new { Metric = "COOLER_TEMPERATURE", Title = "Check cooler stability", Action = "Review cooler temperature stability because final product shape is less stable than the benchmark.", Kpi = "Cooler temperature", Type = AIActionType.EnvironmentalReview },
            new { Metric = "FREEZER_TEMPERATURE", Title = "Check freezer stability", Action = "Review freezer temperature stability before the next production decision.", Kpi = "Freezer temperature", Type = AIActionType.EnvironmentalReview },
            new { Metric = "BOX_WEIGHT_G", Title = "Keep box weight safely above minimum", Action = "Review box weight trend and avoid settings that could create boxes under the minimum allowed weight.", Kpi = "Box weight", Type = AIActionType.CheckPackaging },
            new { Metric = "DEFECT_RATE_PCT", Title = "Reduce VIES defect risk", Action = "Review VIES defect trend together with final dimensions and oven/cooler stability.", Kpi = "VIES defects", Type = AIActionType.QualityHoldReview }
        };

        var now = DateTime.UtcNow;
        for (var i = existing; i < 24; i++)
        {
            var item = productProfiles[i % productProfiles.Count];
            var run = item.Runs[i % item.Runs.Count];
            var scenario = scenarios[i % scenarios.Length];
            var createdAt = now.AddDays(-(i % 12)).AddMinutes(-i * 7);
            var accepted = i % 8 != 7;
            var successful = accepted && i % 10 != 5;
            var before = 100m + DemoWave(i, 8m);
            var after = before + (successful ? Math.Abs(DemoWave(i + 3, 4m)) + 1m : -1m);

            var liveWindow = new AILiveWindowFeature
            {
                RunId = run.Id,
                ProductId = item.Product.Id,
                LineId = LineId,
                ShiftCode = i % 3 == 0 ? "A" : i % 3 == 1 ? "B" : "C",
                WindowStartUtc = createdAt.AddMinutes(-5),
                WindowEndUtc = createdAt,
                LineStatus = "Running",
                ProductsPerHour = item.Profile.ProductsPerHour + DemoWave(i, 55m),
                DefectRatePct = Math.Clamp(item.Profile.BaseDefectRatePct + DemoWave(i, 0.35m), 0.1m, 5m),
                AverageLineSpeed = item.Profile.TargetSpeedMps + DemoWave(i, 0.018m),
                AverageP1Length = item.Profile.P1Length + DemoWave(i, 0.8m),
                AverageP2Length = item.Profile.P2Length + DemoWave(i, 0.8m),
                AverageP3Length = item.Profile.P3Length + DemoWave(i, 0.8m),
                AverageEstimatedWeightG = item.Profile.NominalP3WeightG + DemoWave(i, item.Profile.NominalP3WeightG * 0.012m),
                AverageBoxWeightG = item.Profile.NominalP3WeightG * item.Profile.PackProductsPerBox + DemoWave(i, item.Profile.NominalP3WeightG * 0.05m),
                AverageProoferTemperature = (item.Profile.Code == "BRD-RYE-750" ? 36.5m : 37.0m) + DemoWave(i, 0.2m),
                AverageProoferTime = (item.Profile.ProofingMinMinutes + item.Profile.ProofingMaxMinutes) / 2m + DemoWave(i, 0.6m),
                AverageOvenZone1Temperature = (item.Profile.Code == "BRD-BAG-350" ? 206m : 184m) + DemoWave(i, 0.25m),
                AverageOvenZone2Temperature = (item.Profile.Code == "BRD-BAG-350" ? 218m : 197m) + DemoWave(i, 0.25m),
                AverageOvenZone3Temperature = (item.Profile.Code == "BRD-BAG-350" ? 224m : 211m) + DemoWave(i, 0.25m),
                AverageOvenZone4Temperature = (item.Profile.Code == "BRD-BAG-350" ? 210m : 205m) + DemoWave(i, 0.25m),
                AverageCoolerTemperature = 5m + DemoWave(i, 0.12m),
                AverageFreezerTemperature = -19m + DemoWave(i, 0.12m),
                AverageDoughTemperature = 25.6m + DemoWave(i, 0.12m),
                AverageWaterTemperature = 16.0m + DemoWave(i, 0.2m),
                DataCompletenessScore = 0.95m,
                CreatedAtUtc = createdAt,
                CreatedBy = PilotSource,
                Source = PilotSource
            };
            db.AILiveWindowFeatures.Add(liveWindow);

            var deviation = new AIDeviationEvent
            {
                RunId = run.Id,
                ProductId = item.Product.Id,
                LiveWindowFeatureId = liveWindow.Id,
                MetricCode = scenario.Metric,
                ActualValue = before,
                ExpectedValue = 100m,
                BenchmarkMedian = 100m,
                BenchmarkP25 = 97m,
                BenchmarkP75 = 103m,
                DeviationValue = before - 100m,
                DeviationPercent = before - 100m,
                Direction = before >= 100m ? "HIGH" : "LOW",
                Severity = accepted ? AISeverity.Warning : AISeverity.Watch,
                Status = accepted ? AIDeviationStatus.Closed : AIDeviationStatus.Acknowledged,
                ConfidenceScore = accepted ? 0.82m : 0.62m,
                DetectionReason = "Demo pilot evidence: controlled recommendation reviewed by production roles.",
                EvidenceJson = $"{{\"demo\":true,\"productCode\":\"{item.Product.Code}\",\"metric\":\"{scenario.Metric}\"}}",
                DedupeKey = $"demo-pilot:{i}:{item.Product.Code}:{scenario.Metric}",
                DetectedAtUtc = createdAt.AddMinutes(-2),
                CreatedAtUtc = createdAt.AddMinutes(-2),
                CreatedBy = PilotSource,
                Source = PilotSource
            };
            db.AIDeviationEvents.Add(deviation);

            var rootCause = new AIRootCauseCandidate
            {
                DeviationEventId = deviation.Id,
                Category = scenario.Type == AIActionType.CheckPackaging ? AIRootCauseCategory.Packaging
                    : scenario.Type == AIActionType.CheckOven ? AIRootCauseCategory.Oven
                    : scenario.Type == AIActionType.EnvironmentalReview ? AIRootCauseCategory.CoolingFreezing
                    : scenario.Type == AIActionType.QualityHoldReview ? AIRootCauseCategory.QualityDefect
                    : AIRootCauseCategory.Proofer,
                CauseCode = "DEMO_PROCESS_REVIEW",
                CauseTitle = scenario.Title,
                EvidenceJson = "{\"demo\":true,\"reviewedByExperts\":true}",
                ContributionScore = accepted ? 0.74m : 0.58m,
                ConfidenceScore = accepted ? 0.78m : 0.60m,
                ConfidenceLevel = accepted ? AIConfidenceLevel.High : AIConfidenceLevel.Medium,
                Rank = 1,
                RecommendedActionType = scenario.Type,
                CreatedAtUtc = createdAt,
                CreatedBy = PilotSource,
                Source = PilotSource
            };
            db.AIRootCauseCandidates.Add(rootCause);

            var recommendation = new AIRecommendation
            {
                DeviationEventId = deviation.Id,
                RunId = run.Id,
                ProductId = item.Product.Id,
                Title = scenario.Title,
                Summary = $"{item.Product.Name}: {scenario.Kpi} is moving away from the best historical pattern. The goal is more products inside target dimensions, less waste, fewer VIES issues, and no boxes under minimum weight.",
                RecommendedAction = scenario.Action,
                ExpectedImpact = successful
                    ? "Expected to improve target-dimension stability, reduce waste risk, and keep packaging weight safely above minimum."
                    : "Useful as a review item, but production chose a different priority during the demo pilot.",
                FollowUpKpi = scenario.Metric,
                ActionType = scenario.Type,
                RiskLevel = AIRiskLevel.Medium,
                ConfidenceScore = accepted ? 0.82m : 0.64m,
                ConfidenceLevel = accepted ? AIConfidenceLevel.High : AIConfidenceLevel.Medium,
                ApprovalRequired = true,
                Status = accepted ? AIRecommendationStatus.Measured : AIRecommendationStatus.Rejected,
                RejectedReason = accepted ? null : "Production manager selected another priority for this pilot window.",
                EvidenceJson = $"{{\"demo\":true,\"productCode\":\"{item.Product.Code}\",\"metric\":\"{scenario.Metric}\"}}",
                StructuredActionsJson = "[{\"step\":1,\"action\":\"Review the trend with operator, QA, maintenance and production manager.\"},{\"step\":2,\"action\":\"Approve only a manual change inside the product recipe range.\"},{\"step\":3,\"action\":\"Check the follow-up KPI in the next production window.\"}]",
                SafetyNotes = "Demo recommendation. Human review is required before any external production adjustment.",
                RecommendationCreatedAtUtc = createdAt,
                ApprovedAtUtc = accepted ? createdAt.AddMinutes(2) : null,
                RejectedAtUtc = accepted ? null : createdAt.AddMinutes(2),
                ImplementedAtUtc = accepted ? createdAt.AddMinutes(8) : null,
                ApprovedBy = accepted ? "production.manager@local" : null,
                RejectedBy = accepted ? null : "production.manager@local",
                ImplementedBy = accepted ? "operator@local" : null,
                CreatedAtUtc = createdAt,
                CreatedBy = PilotSource,
                Source = PilotSource
            };
            db.AIRecommendations.Add(recommendation);

            db.AIRecommendationFeedback.Add(new AIRecommendationFeedback
            {
                RecommendationId = recommendation.Id,
                Accepted = accepted,
                ActionImplemented = accepted,
                FeedbackType = accepted ? "ACCEPTED_USEFUL" : "REVIEWED_NOT_SELECTED",
                ResultAfterAction = accepted ? "Operator, QA, Maintenance and Production manager reviewed the recommendation and confirmed it was useful for the demo pilot." : "Operator, QA, Maintenance and Production manager reviewed the recommendation but selected another priority.",
                ManagerOperatorComment = "Operator, QA, Maintenance and Production manager demo review recorded.",
                UserEmail = accepted ? "operator.qa.maintenance.production.manager@local" : "production.manager@local",
                FeedbackAtUtc = createdAt.AddMinutes(10),
                CreatedAtUtc = createdAt.AddMinutes(10),
                CreatedBy = PilotSource,
                Source = PilotSource
            });

            db.AIRecommendationWorkflowAudits.Add(new AIRecommendationWorkflowAudit
            {
                RecommendationId = recommendation.Id,
                TransitionType = accepted ? "APPROVED_IMPLEMENTED_MEASURED" : "REVIEWED_REJECTED",
                PreviousStatus = "Pending",
                NewStatus = accepted ? "Measured" : "Rejected",
                Actor = accepted ? "Operator QA Maintenance Production Manager" : "Production Manager",
                TransitionedAtUtc = createdAt.AddMinutes(9),
                PolicyDecision = "AllowedHumanReviewOnly",
                MachineControlAllowed = false,
                ActorComment = "Demo pilot evidence review.",
                ResultAfterExternalAction = accepted ? "Follow-up KPI improved in the demo data." : null,
                SafetyBoundary = "Human review only; no machine control.",
                EvidenceJson = "{\"demoPilot\":true}",
                CreatedAtUtc = createdAt.AddMinutes(9),
                CreatedBy = PilotSource,
                Source = PilotSource
            });

            if (accepted)
            {
                db.AIRecommendationOutcomes.Add(new AIRecommendationOutcome
                {
                    RecommendationId = recommendation.Id,
                    MetricCode = scenario.Metric,
                    MetricBefore = before,
                    MetricAfter = after,
                    Delta = after - before,
                    MeasuredWindowMinutes = 30,
                    Successful = successful,
                    Comment = successful ? "Demo KPI improved after external human-approved review." : "Demo KPI did not improve enough in this window.",
                    MeasuredAtUtc = createdAt.AddMinutes(35),
                    CreatedAtUtc = createdAt.AddMinutes(35),
                    CreatedBy = PilotSource,
                    Source = PilotSource
                });
            }
        }

        await db.SaveChangesAsync();
    }

    private static async Task EnsureDemoValidationHintsAsync(AppDbContext db)
    {
        if (await db.AIValidationEvidenceRecords.AnyAsync(x => x.Source == SeedSource)) return;

        db.AIValidationEvidenceRecords.Add(new AIValidationEvidenceRecord
        {
            ReleaseVersion = "demo-client-sandbox",
            EvidenceType = "DEMO_DATASET",
            Title = "Client demo production-like bakery dataset",
            EvidenceUri = "docs/CLIENT_DEMO_REALISTIC_SIMULATOR.md",
            Owner = "Demo environment",
            Status = "READY_FOR_DEMO",
            RecordedBy = "demo-seed",
            RecordedAtUtc = DateTime.UtcNow,
            Notes = "Three demo bread SKUs with 36, 24, and 12 historical runs. P2 dimensions are larger than P1; P3 is slightly smaller than P2 after bake/freeze. Snapshot quality is demo-ready for benchmark recalculation.",
            CreatedBy = SeedSource,
            Source = SeedSource
        });
    }


    /// <summary>
    /// Seeds a small, response-ready AI learning data set for laptop demos. The rows are
    /// deterministic demo evidence only: they create mature P1-anchored 10-minute cohorts,
    /// a clear line-speed/productivity sensitivity model and one draft numeric candidate.
    /// No PLC/SCADA/HMI/recipe/machine-control data is written or implied.
    /// </summary>
    private static async Task EnsureDemoLearningEvidenceAsync(AppDbContext db, IReadOnlyList<DemoBreadProfile> profiles, ILogger logger)
    {
        var profile = profiles.FirstOrDefault(x => x.Code == "BRD-WHT-500");
        if (profile is null) return;

        var product = await db.Products.FirstOrDefaultAsync(x => x.Code == profile.Code);
        if (product is null) return;

        var recipe = await db.ProductRecipes.AsNoTracking()
            .Where(x => x.ProductId == product.Id && x.IsCurrent)
            .OrderByDescending(x => x.Version)
            .FirstOrDefaultAsync();

        // Refresh only demo-owned learning rows so an already-running demo always has a
        // latest selectable cohort. Do not touch operator/user data, live measurements or
        // production-control settings.
        var oldRuns = await db.Runs.Where(x => x.Source == LearningEvidenceSource).ToListAsync();
        var oldRunIds = oldRuns.Select(x => x.Id).ToList();
        var oldCohortIds = await db.AICohortFeatureVectors
            .Where(x => x.Source == LearningEvidenceSource || oldRunIds.Contains(x.RunId))
            .Select(x => x.CohortId)
            .ToListAsync();
        var oldCandidateIds = await db.AINumericRecommendationCandidates
            .Where(x => x.Source == LearningEvidenceSource || oldCohortIds.Contains(x.CohortId))
            .Select(x => x.Id)
            .ToListAsync();

        if (oldCandidateIds.Count > 0 || oldCohortIds.Count > 0)
            db.AIRecommendationSimulationResults.RemoveRange(await db.AIRecommendationSimulationResults.Where(x => oldCandidateIds.Contains(x.RecommendationCandidateId) || oldCohortIds.Contains(x.CohortId)).ToListAsync());
        if (oldCohortIds.Count > 0)
        {
            db.AINumericRecommendationCandidates.RemoveRange(await db.AINumericRecommendationCandidates.Where(x => oldCohortIds.Contains(x.CohortId)).ToListAsync());
            db.AIProcessStageFeatureVectors.RemoveRange(await db.AIProcessStageFeatureVectors.Where(x => oldCohortIds.Contains(x.CohortId)).ToListAsync());
            db.AIMinuteProcessFeatureVectors.RemoveRange(await db.AIMinuteProcessFeatureVectors.Where(x => x.CohortId.HasValue && oldCohortIds.Contains(x.CohortId.Value)).ToListAsync());
            db.AIRowPositionFeatureVectors.RemoveRange(await db.AIRowPositionFeatureVectors.Where(x => oldCohortIds.Contains(x.CohortId)).ToListAsync());
            db.AICohortFeatureVectors.RemoveRange(await db.AICohortFeatureVectors.Where(x => oldCohortIds.Contains(x.CohortId)).ToListAsync());
        }
        db.AIHistoricalSensitivityModels.RemoveRange(await db.AIHistoricalSensitivityModels.Where(x => x.Source == LearningEvidenceSource).ToListAsync());
        if (oldRuns.Count > 0) db.Runs.RemoveRange(oldRuns);
        await db.SaveChangesAsync();

        logger.LogInformation("Seeding response-ready AI learning demo cohorts for {ProductCode}", profile.Code);

        var now = DateTime.UtcNow;
        var historicalCount = 36;
        var allCohorts = new List<AICohortFeatureVector>();
        AICohortFeatureVector? current = null;

        for (var i = 0; i <= historicalCount; i++)
        {
            var isCurrent = i == historicalCount;
            var start = isCurrent ? now.AddMinutes(-13) : now.AddHours(-10).AddMinutes(i * 12);
            if (!isCurrent)
                start = new DateTime(start.Year, start.Month, start.Day, start.Hour, start.Minute - start.Minute % 10, 0, DateTimeKind.Utc);
            var end = isCurrent ? now.AddMinutes(-3) : start.AddMinutes(10);
            var lineSpeed = isCurrent ? 0.79m : Math.Round(0.78m + (i % 12) * 0.011m + (i / 12) * 0.006m, 4);
            var producedPerHour = isCurrent
                ? 6180m
                : Math.Round(5700m + (lineSpeed - 0.78m) * 15000m + DemoWave(i, 28m), 2);
            var p1Count = (int)Math.Round(producedPerHour / 6m, MidpointRounding.AwayFromZero);
            var p2Count = p1Count;
            var visCount = Math.Max(1, p1Count - (isCurrent ? 2 : i % 2));
            var p3Count = Math.Max(1, visCount - (isCurrent ? 1 : 0));
            var manualSortLoss = Math.Max(0, visCount - p3Count);
            var productsPerBox = profile.PackProductsPerBox;
            var expectedBoxes = p3Count / productsPerBox;
            var loose = p3Count % productsPerBox;
            var selectedBoxes = expectedBoxes;
            var minimumBoxWeight = profile.NominalP3WeightG * productsPerBox;
            var avgBoxWeight = minimumBoxWeight + 18m + DemoWave(i, 3m);
            var totalOverMinimumKg = Math.Round(Math.Max(0m, avgBoxWeight - minimumBoxWeight) * selectedBoxes / 1000m, 3);
            var giveawayValue = Math.Round(totalOverMinimumKg * 1.9m, 2);
            var oee = Math.Round(0.795m + (producedPerHour - 5700m) / 22000m, 4);

            var run = new Run
            {
                ProductId = product.Id,
                StartUtc = start,
                ProductionEndUtc = end,
                EndUtc = end.AddMinutes(2),
                Status = RunStatus.Closed,
                LineId = LineId,
                CreatedAtUtc = start,
                CreatedBy = LearningEvidenceSource,
                Source = LearningEvidenceSource
            };
            db.Runs.Add(run);
            await db.SaveChangesAsync();

            var cohort = new AICohortFeatureVector
            {
                RunId = run.Id,
                ProductId = product.Id,
                RecipeId = recipe?.Id,
                LineId = LineId,
                ShiftCode = "DEMO",
                P1StartUtc = start,
                P1EndUtc = end,
                P1FirstSeq = 1,
                P1LastSeq = p1Count,
                P1Count = p1Count,
                P2FirstSeq = 1,
                P2LastSeq = p2Count,
                P2Count = p2Count,
                P1ToP2MatchedCount = p2Count,
                VISFirstTsUtc = start.AddMinutes(2),
                VISLastTsUtc = end.AddMinutes(2),
                VISCount = visCount,
                VISDefectCount = isCurrent ? 3 : i % 4,
                VISDefectRatePct = Math.Round((isCurrent ? 3m : i % 4) * 100m / Math.Max(1, visCount), 3),
                P3StartTsComputedUtc = start.AddMinutes(5),
                P3EndTsComputedUtc = end.AddMinutes(5),
                P3Count = p3Count,
                ManualSortLossCount = manualSortLoss,
                ManualSortLossPct = Math.Round(manualSortLoss * 100m / Math.Max(1, visCount), 3),
                ProductsPerBox = productsPerBox,
                ExpectedFullBoxCount = expectedBoxes,
                RemainingLooseProducts = loose,
                PackagedProductEquivalent = expectedBoxes * productsPerBox,
                SelectedBoxCount = selectedBoxes,
                AverageBoxWeightG = avgBoxWeight,
                MinimumBoxWeightG = minimumBoxWeight,
                MaximumBoxWeightG = avgBoxWeight + 5m,
                BoxWeightStdDevG = 2.4m,
                UnderweightBoxCount = 0,
                UnderweightBoxPct = 0m,
                AverageOverMinimumG = avgBoxWeight - minimumBoxWeight,
                TotalOverMinimumKg = totalOverMinimumKg,
                UnderweightFullBoxLossUnits = 0m,
                GiveawayKg = totalOverMinimumKg,
                GiveawayValue = giveawayValue,
                KnownPackagingLossValue = giveawayValue,
                PackagingValueCompleteness = "complete",
                ProducedProductsPerHour = producedPerHour,
                P2ConfirmedProductsPerHour = producedPerHour,
                VISProductsPerHour = Math.Round(visCount / 10m * 60m, 2),
                P3ProductsPerHour = Math.Round(p3Count / 10m * 60m, 2),
                PackagedProductsPerHour = Math.Round(expectedBoxes * productsPerBox / 10m * 60m, 2),
                ExpectedProductsPerHourFromMasterdata = profile.ProductsPerHour,
                ExpectedProductsPerHourFromHistoricalBaseline = profile.ProductsPerHour,
                ProductivityLossUnits = Math.Max(0m, profile.ProductsPerHour - producedPerHour),
                ProductivityLossPct = Math.Round(Math.Max(0m, profile.ProductsPerHour - producedPerHour) * 100m / profile.ProductsPerHour, 3),
                OeeAvailabilityLoss = 0.01m,
                OeePerformanceLoss = Math.Round(Math.Max(0m, profile.ProductsPerHour - producedPerHour) / profile.ProductsPerHour, 4),
                OeeQualityLoss = 0.004m,
                OeeTotal = Math.Clamp(oee, 0.70m, 0.92m),
                DiscardedDoughBatchVirtualProducts = 0m,
                P1AvgLength = profile.P1Length + DemoWave(i, 0.25m),
                P1AvgWidth = profile.P1Width + DemoWave(i, 0.16m),
                P1AvgHeight = profile.P1Height + DemoWave(i, 0.14m),
                P1AvgVolume = profile.P1Width * profile.P1Length * profile.P1Height,
                P2AvgLength = profile.P2Length + DemoWave(i, 0.25m),
                P2AvgWidth = profile.P2Width + DemoWave(i, 0.16m),
                P2AvgHeight = profile.P2Height + DemoWave(i, 0.14m),
                P2AvgVolume = profile.P2Width * profile.P2Length * profile.P2Height,
                P3AvgLength = profile.P3Length + DemoWave(i, 0.20m),
                P3AvgWidth = profile.P3Width + DemoWave(i, 0.14m),
                P3AvgHeight = profile.P3Height + DemoWave(i, 0.12m),
                P3AvgVolume = profile.P3Width * profile.P3Length * profile.P3Height,
                P1ToP2GrowthLength = profile.P2Length - profile.P1Length,
                P1ToP2GrowthWidth = profile.P2Width - profile.P1Width,
                P1ToP2GrowthHeight = profile.P2Height - profile.P1Height,
                P1ToP2GrowthVolume = profile.P2Width * profile.P2Length * profile.P2Height - profile.P1Width * profile.P1Length * profile.P1Height,
                P3OutOfSpecCount = 0,
                P3OutOfSpecPct = 0m,
                DominantProblemCode = isCurrent ? "SEVERE_PRODUCTIVITY_LOSS" : "STABLE_PRODUCTIVITY_BASELINE",
                DominantProblemSummary = isCurrent ? "Productivity below historical line-speed response baseline" : "Stable comparable productivity baseline",
                DecisionPriorityJson = AIHistoricalLearningJson.Json(new
                {
                    dominant = new { code = isCurrent ? "SEVERE_PRODUCTIVITY_LOSS" : "STABLE_PRODUCTIVITY_BASELINE", title = isCurrent ? "Productivity below historical line-speed response baseline" : "Stable comparable baseline" },
                    advisoryOnly = true,
                    demoEvidence = true,
                    priorityOrder = new[]
                    {
                        new { code = "SEVERE_PRODUCTIVITY_LOSS", rank = 2, title = "Productivity below target", value = Math.Round(Math.Max(0m, profile.ProductsPerHour - producedPerHour), 2), action = "Review line speed evidence against mature comparable cohorts; human approval required. Do not infer P3 or packaging loss before downstream evidence arrives.", blocksPackagingOptimization = false }
                    }
                }),
                LineModelConfidence = 96m,
                DataCompletenessScore = 96m,
                ActionReadinessStatus = isCurrent ? "EvidenceReadyForHumanReviewedNumericRecommendation" : "HistoricalBaselineApproved",
                RecommendationAllowed = true,
                RecommendationBlockedReason = null,
                DataQualityStatus = "Approved",
                DecisionPolicyStatus = "AdvisoryOnlyHumanApprovalRequired",
                LineModelVersion = "p1_anchored_10m_flow_v1_demo_response_ready",
                EvidenceJson = AIHistoricalLearningJson.Json(new
                {
                    demo = true,
                    advisoryOnly = true,
                    noMachineControl = true,
                    purpose = "Response-ready demo evidence for local Llama / deterministic reasoning. It never writes to production controls.",
                    flow = "P1 anchored 10-minute product-flow cohort; packaging derived from P3Count and ProductsPerBox."
                }),
                CreatedAtUtc = start,
                CreatedBy = LearningEvidenceSource,
                Source = LearningEvidenceSource
            };
            db.AICohortFeatureVectors.Add(cohort);
            await db.SaveChangesAsync();

            AddDemoRowPositionFeatures(db, cohort, profile);
            AddDemoStageFeature(db, cohort, "LINE", "LINE_SPEED_MPS", lineSpeed, profile.TargetSpeedMps, 0.70m, 0.95m, 10);
            AddDemoStageFeature(db, cohort, "PROOFER", "PROOFER_TEMPERATURE_C", 37.0m + DemoWave(i, 0.08m), 37.0m, 35m, 39m, 10);
            AddDemoStageFeature(db, cohort, "OVEN", "OVEN_ZONE_2_TEMPERATURE_C", 197m + DemoWave(i, 0.15m), 197m, 190m, 205m, 10);
            AddDemoStageFeature(db, cohort, "PACKAGING", "AVERAGE_BOX_WEIGHT_G", avgBoxWeight, minimumBoxWeight + 18m, minimumBoxWeight, minimumBoxWeight + 60m, 10);
            allCohorts.Add(cohort);
            if (isCurrent) current = cohort;
        }

        if (current is null) return;

        var sensitivity = new AIHistoricalSensitivityModel
        {
            ProductId = product.Id,
            RecipeId = recipe?.Id,
            LineId = LineId,
            ShiftCode = "DEMO",
            StageCode = "LINE",
            InputMetricCode = "LINE_SPEED_MPS",
            OutputMetricCode = "PRODUCED_PRODUCTS_PER_HOUR",
            SampleSize = allCohorts.Count,
            EffectDirection = "positive",
            EffectSize = 15000m,
            Correlation = 0.94m,
            Confidence = 0.86m,
            ResidualError = 42m,
            RobustEffectSize = 15000m,
            ModelFamily = "demo-linear-response-ready-v1",
            LagMinutes = 0,
            UsedByLlama = true,
            SupportsRecommendation = true,
            DriverRank = 6,
            ApplicableContext = "Demo-only mature comparable white bread cohorts with safe downstream quality gates.",
            WeakCorrelationWarning = false,
            NotEnoughHistoricalData = false,
            EvidenceJson = AIHistoricalLearningJson.Json(new { demo = true, pairs = allCohorts.Count, advisoryOnly = true, noMachineControl = true }),
            ComputedAtUtc = now,
            CreatedAtUtc = now,
            CreatedBy = LearningEvidenceSource,
            Source = LearningEvidenceSource
        };
        db.AIHistoricalSensitivityModels.Add(sensitivity);
        await db.SaveChangesAsync();

        var candidate = new AINumericRecommendationCandidate
        {
            CohortId = current.CohortId,
            ProductId = product.Id,
            SensitivityModelId = sensitivity.Id,
            RecommendationType = "line speed review",
            ParameterCode = "LINE_SPEED_MPS",
            CurrentObservedValue = 0.79m,
            TargetValue = 0.82m,
            ProposedAdjustment = 0.03m,
            Unit = "m/s",
            HistoricalSampleSize = allCohorts.Count,
            Confidence = 0.86m,
            ExpectedOeeImprovement = 1.125m,
            ExpectedProductivityImprovement = 450m,
            ExpectedManualSortLossReduction = 0m,
            ExpectedVISDefectReduction = 0m,
            ExpectedP3ComplianceChange = 0m,
            ExpectedAverageBoxWeightChangeG = null,
            ExpectedPackagingGiveawayReductionKg = null,
            ExpectedUnderweightRiskChangePct = 0m,
            ExpectedEconomicValue = Math.Round(450m / 60m * (product.ValuePerUnit ?? product.CostPerUnit ?? 0m), 2),
            SuccessProbability = 0.79m,
            UnderweightSafetyStatus = "Safe",
            RiskLevel = "Medium",
            Status = "Draft",
            HumanApprovalRequired = true,
            AdvisoryOnly = true,
            HistoricalBasisJson = AIHistoricalLearningJson.Json(new { sensitivity.SampleSize, sensitivity.EffectSize, sensitivity.Correlation, sensitivity.Confidence, demo = true }),
            RiskJson = AIHistoricalLearningJson.Json(new { riskIfApplied = "Human-approved line speed review must stay inside masterdata range and be verified over completed cohorts.", riskIfNotApplied = "The observed productivity gap may continue." }),
            EvidenceJson = AIHistoricalLearningJson.Json(new { advisoryOnly = true, noMachineControl = true, stage = "LINE", deterministicCandidate = true }),
            OperatorSummary = "Demo-ready candidate: review line speed by +0.03 m/s, human approval required, no automatic control.",
            EngineerAuditSummary = "Seeded demo evidence provides >=30 comparable cohorts and a high-confidence line-speed/productivity sensitivity model. Advisory-only.",
            CreatedAtModelUtc = now,
            CreatedAtUtc = now,
            CreatedBy = LearningEvidenceSource,
            Source = LearningEvidenceSource
        };
        db.AINumericRecommendationCandidates.Add(candidate);
        await db.SaveChangesAsync();

        db.AIRecommendationSimulationResults.Add(new AIRecommendationSimulationResult
        {
            RecommendationCandidateId = candidate.Id,
            CohortId = current.CohortId,
            ExpectedOeeChangeMin = 0.7m,
            ExpectedOeeChangeMax = 1.4m,
            ExpectedProductsPerHourChange = candidate.ExpectedProductivityImprovement,
            ExpectedManualSortLossChangePct = 0m,
            ExpectedVISDefectRateChangePct = 0m,
            ExpectedP3ComplianceChangePct = 0m,
            ExpectedUnderweightRiskChangePct = 0m,
            ExpectedEconomicValue = candidate.ExpectedEconomicValue,
            Confidence = candidate.Confidence,
            SimulationJson = AIHistoricalLearningJson.Json(new { demo = true, advisoryOnly = true, noMachineControl = true, parameter = candidate.ParameterCode, proposedAdjustment = candidate.ProposedAdjustment }),
            CreatedAtUtc = now,
            CreatedBy = LearningEvidenceSource,
            Source = LearningEvidenceSource
        });
        await db.SaveChangesAsync();
    }

    private static void AddDemoRowPositionFeatures(AppDbContext db, AICohortFeatureVector cohort, DemoBreadProfile profile)
    {
        for (var pos = 1; pos <= 6; pos++)
        {
            db.AIRowPositionFeatureVectors.Add(new AIRowPositionFeatureVector
            {
                CohortId = cohort.CohortId,
                PointCode = "P2",
                RowIndex = 1,
                PosInRow = pos,
                SideGroup = pos <= 2 ? "left" : pos <= 4 ? "middle" : "right",
                SampleCount = 32,
                AvgLength = profile.P2Length + DemoWave(pos, 0.08m),
                AvgWidth = profile.P2Width + DemoWave(pos, 0.05m),
                AvgHeight = profile.P2Height + DemoWave(pos, 0.05m),
                AvgVolume = profile.P2Width * profile.P2Length * profile.P2Height,
                StdLength = 0.4m,
                StdWidth = 0.3m,
                StdHeight = 0.3m,
                StdVolume = 120m,
                CvLength = 0.25m,
                CvWidth = 0.25m,
                CvHeight = 0.25m,
                CvVolume = 0.35m,
                DeltaFromCohortAvgVolume = DemoWave(pos, 70m),
                StabilityScore = 96m,
                CreatedAtUtc = cohort.CreatedAtUtc,
                CreatedBy = LearningEvidenceSource,
                Source = LearningEvidenceSource
            });
        }
    }

    private static void AddDemoStageFeature(AppDbContext db, AICohortFeatureVector cohort, string stageCode, string metricCode, decimal value, decimal? target, decimal? lower, decimal? upper, int minutes)
    {
        db.AIProcessStageFeatureVectors.Add(new AIProcessStageFeatureVector
        {
            CohortId = cohort.CohortId,
            StageCode = stageCode,
            MetricCode = metricCode,
            MinuteCount = minutes,
            AvgValue = value,
            MinValue = value - 0.01m,
            MaxValue = value + 0.01m,
            TargetValue = target,
            LowerLimit = lower,
            UpperLimit = upper,
            OutOfRangeMinutePct = 0m,
            SevereOutOfRangeMinutePct = 0m,
            StepChangeMagnitude = 0m,
            MissingMinuteCount = 0,
            DataQualityStatus = "Approved",
            EvidenceJson = AIHistoricalLearningJson.Json(new { demo = true, advisoryOnly = true, noMachineControl = true }),
            CreatedAtUtc = cohort.CreatedAtUtc,
            CreatedBy = LearningEvidenceSource,
            Source = LearningEvidenceSource
        });
    }

    private static decimal DemoWave(int index, decimal amplitude)
    {
        return Math.Round((((index % 9) - 4) / 4m) * amplitude, 4, MidpointRounding.AwayFromZero);
    }

    private static decimal Jitter(Random rng, decimal center, decimal amplitude)
    {
        return Math.Round(center + ((decimal)rng.NextDouble() * 2m - 1m) * amplitude, 3);
    }

    private static decimal Weight(decimal width, decimal length, decimal height, decimal density)
    {
        return Math.Round(width * length * height / 1000m * density, 1);
    }

    private static decimal Avg(IReadOnlyList<decimal> values) => values.Count == 0 ? 0m : Math.Round(values.Average(), 3);
    private static decimal Round(decimal value) => Math.Round(value, 4, MidpointRounding.AwayFromZero);

    private static decimal Percentile(IReadOnlyList<decimal> values, decimal percentile)
    {
        if (values.Count == 0) return 0m;
        if (values.Count == 1) return values[0];
        var pos = (values.Count - 1) * percentile;
        var lower = (int)Math.Floor(pos);
        var upper = (int)Math.Ceiling(pos);
        if (lower == upper) return values[lower];
        var fraction = pos - lower;
        return values[lower] + (values[upper] - values[lower]) * fraction;
    }

    private static decimal StdDev(IReadOnlyList<decimal> values)
    {
        if (values.Count <= 1) return 0m;
        var mean = values.Average();
        var variance = values.Sum(x => (x - mean) * (x - mean)) / values.Count;
        return (decimal)Math.Sqrt((double)variance);
    }

    private sealed record DemoBreadProfile(
        string Code,
        string Name,
        string Description,
        decimal NominalP3WeightG,
        decimal CostPerUnit,
        decimal ValuePerUnit,
        decimal CostPerHour,
        int IdealCycleTimeSec,
        decimal TargetSpeedMps,
        int ProofingMinMinutes,
        int ProofingMaxMinutes,
        int VisToP3Minutes,
        int RunHistoryCount,
        decimal P1Width,
        decimal P1Length,
        decimal P1Height,
        decimal P2Width,
        decimal P2Length,
        decimal P2Height,
        decimal P3Width,
        decimal P3Length,
        decimal P3Height,
        decimal DensityP1,
        decimal DensityP2,
        decimal DensityP3,
        decimal ProductsPerHour,
        int PackProductsPerBox,
        decimal BaseDefectRatePct,
        decimal OeeTotal,
        decimal DataQuality);
}
