using System.Text;
using Serilog.Formatting.Compact;
using Serilog.Context;
using Serilog;
using Prometheus;
using OpenTelemetry.Trace;
using OpenTelemetry.Resources;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using System.Text.Json;
using System.Diagnostics;
using System.Security.Claims;
using Bakery.Api.Data;
using Bakery.Api.Models;
using Bakery.Api.Services;
using Bakery.Api.Hubs;
using Bakery.Api.Middleware;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using Microsoft.Extensions.DependencyInjection;
using StackExchange.Redis;
using System.Threading.RateLimiting;

Log.Logger = new LoggerConfiguration()
    .Enrich.FromLogContext()
    .WriteTo.Console(new RenderedCompactJsonFormatter())
    .CreateBootstrapLogger();

var builder = WebApplication.CreateBuilder(args);

builder.Host.UseSerilog((context, services, loggerConfiguration) =>
{
    loggerConfiguration
        .ReadFrom.Configuration(context.Configuration)
        .ReadFrom.Services(services)
        .Enrich.FromLogContext()
        .WriteTo.Console(new RenderedCompactJsonFormatter());
});

ProductionConfigurationValidator.Validate(builder.Configuration, builder.Environment);

builder.Services.Configure<JwtOptions>(builder.Configuration.GetSection("Jwt"));
builder.Services.Configure<EdgeApiKeyAuthenticationOptions>(builder.Configuration.GetSection("EdgeIngest"));
builder.Services.Configure<AuthSecurityOptions>(builder.Configuration.GetSection("AuthSecurity"));
builder.Services.Configure<CsrfOptions>(builder.Configuration.GetSection("Csrf"));
builder.Services.Configure<MfaOptions>(builder.Configuration.GetSection("Mfa"));
builder.Services.Configure<PasswordResetOptions>(builder.Configuration.GetSection("PasswordReset"));
builder.Services.Configure<EnterpriseAuthOptions>(builder.Configuration.GetSection("EnterpriseAuth"));
builder.Services.Configure<ObservabilityOptions>(builder.Configuration.GetSection("Observability"));
builder.Services.Configure<AcquisitionOptions>(builder.Configuration.GetSection("Acquisition"));
builder.Services.Configure<IndustrialAcquisitionOptions>(builder.Configuration.GetSection("IndustrialAcquisition"));
builder.Services.Configure<WorkerRuntimeOptions>(builder.Configuration.GetSection("BackgroundWorkers"));
builder.Services.Configure<AnalyticsBucketRollupOptions>(builder.Configuration.GetSection("BackgroundWorkers:AnalyticsBucketRollup"));

builder.Services.AddDbContext<AppDbContext>(opt =>
{
    opt.UseNpgsql(builder.Configuration.GetConnectionString("Db"));
});

var migrationMode = builder.Configuration.GetValue<string>("DatabaseMigrations:Mode") ?? "Startup";
var migrateOnly = args.Any(arg => string.Equals(arg, "--migrate-only", StringComparison.OrdinalIgnoreCase)) ||
                  string.Equals(migrationMode, "ApplyAndExit", StringComparison.OrdinalIgnoreCase) ||
                  string.Equals(migrationMode, "MigrateOnly", StringComparison.OrdinalIgnoreCase);

if (migrateOnly)
{
    await using var migrationProvider = builder.Services.BuildServiceProvider(new ServiceProviderOptions
    {
        ValidateScopes = true
    });
    await using var migrationScope = migrationProvider.CreateAsyncScope();
    var db = migrationScope.ServiceProvider.GetRequiredService<AppDbContext>();
    var startupLogger = migrationScope.ServiceProvider
        .GetRequiredService<ILoggerFactory>()
        .CreateLogger("StartupSafety");

    startupLogger.LogInformation("Running database migrations in minimal apply-and-exit mode.");
    await DbMigrationService.ApplyAsync(db, builder.Configuration, builder.Environment, startupLogger, forceApplyAndExitMode: true);
    startupLogger.LogInformation("Database migrations completed. Exiting without starting API listeners.");
    return;
}

var redisConnectionString = builder.Configuration.GetValue<string>("Redis:ConnectionString") ?? "localhost:6379";
if (builder.Environment.IsProduction() && !redisConnectionString.Contains("password=", StringComparison.OrdinalIgnoreCase))
{
    throw new InvalidOperationException("Redis__ConnectionString must include a password in Production.");
}

builder.Services.AddSingleton<IConnectionMultiplexer>(_ => ConnectionMultiplexer.Connect(redisConnectionString));
builder.Services.AddSingleton<BackgroundWorkerMonitor>();
builder.Services.AddSingleton<DistributedWorkerLease>();
builder.Services.AddSingleton<ILiveRealtimeService, LiveRealtimeService>();

builder.Services.AddSingleton<IVisImageCache, VisImageCache>();
builder.Services.AddSingleton<JwtTokenService>();
builder.Services.AddSingleton<AuthAttemptService>();
builder.Services.AddSingleton<MfaService>();
builder.Services.AddSingleton<PasswordResetService>();
builder.Services.AddSingleton<SimulatorManager>();
builder.Services.AddSingleton<IAcquisitionSource, SimulatorAcquisitionSource>();
builder.Services.AddSingleton<AcquisitionSourceCatalog>();
builder.Services.AddSingleton<AcquisitionIngestWriter>();
builder.Services.AddScoped<AcquisitionIngestRepository>();
builder.Services.AddScoped<IndustrialAcquisitionQueryService>();
builder.Services.AddScoped<IndustrialAcquisitionPilotReadinessService>();
builder.Services.AddScoped<IndustrialAcquisitionMarketReadinessService>();
builder.Services.AddScoped<LinePieceIdentityMatcher>();
builder.Services.AddHttpClient<EdgeAcquisitionClient>();
builder.Services.AddHostedService<AcquisitionIngestBackgroundService>();
builder.Services.AddScoped<OeeService>();
builder.Services.AddScoped<AuditService>();
builder.Services.AddScoped<AnalyticsBucketService>();
builder.Services.AddScoped<AIRunFeatureSnapshotService>();
builder.Services.AddScoped<AIProductBenchmarkService>();
builder.Services.AddScoped<AILiveFeatureWindowService>();
builder.Services.AddScoped<AILiveDeviationMonitorService>();
builder.Services.AddScoped<AIRootCauseScoringService>();
builder.Services.AddScoped<AIRecommendationService>();
builder.Services.AddScoped<AIRecommendationWorkflowService>();
builder.Services.AddScoped<AIPackagingCohortMatcherService>();
builder.Services.AddScoped<AIRowBalanceAnalysisService>();
builder.Services.AddScoped<AICohortBenchmarkService>();
builder.Services.AddScoped<AICohortFlowWindowService>();
builder.Services.AddScoped<AIFineTunePredictionService>();
builder.Services.AddScoped<AIFineTuneRecommendationService>();
builder.Services.AddScoped<AIEncoderTravelTimeEstimatorService>();
builder.Services.AddScoped<AICohortFeatureVectorService>();
builder.Services.AddScoped<AIHistoricalLearningService>();
builder.Services.AddScoped<AINumericRecommendationSolverService>();
builder.Services.AddScoped<AIAdvisorPilotService>();
builder.Services.AddScoped<AIAdvisorProductionGovernanceService>();
builder.Services.AddScoped<GovernanceSignoffService>();
builder.Services.Configure<LlamaReasoningOptions>(builder.Configuration.GetSection("Llama"));
builder.Services.AddHttpClient<LlamaHttpInferenceClient>(client =>
{
    // Local LLM calls can exceed the default 100s HttpClient timeout on CPU-bound Ollama hosts.
    // LlamaHttpInferenceClient owns the per-request timeout via Llama__TimeoutSeconds, so keep
    // HttpClient itself uncapped and let the configured cancellation token provide the limit.
    client.Timeout = Timeout.InfiniteTimeSpan;
});
builder.Services.AddScoped<AILlamaReasoningService>();
builder.Services.AddSingleton<LlmRecommendationSafetyService>();
builder.Services.AddScoped<ShiftResolverService>();
builder.Services.AddScoped<LineIdentityService>();

var workerRuntime = builder.Configuration.GetSection("BackgroundWorkers").Get<WorkerRuntimeOptions>() ?? new WorkerRuntimeOptions();
if (builder.Environment.IsProduction() && workerRuntime.Mode.Equals("ApiAndWorkers", StringComparison.OrdinalIgnoreCase))
{
    throw new InvalidOperationException("BackgroundWorkers__Mode=ApiAndWorkers is development-only. Use ApiOnly for API replicas and WorkerOnly for the dedicated worker in Production.");
}

if (workerRuntime.WorkersEnabled)
{
    builder.Services.AddHostedService<LineMonitoringService>();
    builder.Services.AddHostedService<TrackingJobService>();
    builder.Services.AddHostedService<RunClosingService>();
    builder.Services.AddHostedService<AlertingService>();
    builder.Services.AddHostedService<AnalyticsBucketRollupWorker>();
    builder.Services.AddHostedService<AIAdvisorLiveMonitorHostedService>();
}

var observability = builder.Configuration.GetSection("Observability").Get<ObservabilityOptions>() ?? new ObservabilityOptions();

builder.Services.AddHealthChecks()
    .AddCheck<LivenessHealthCheck>("self", tags: new[] { "live" })
    .AddCheck<DatabaseReadinessHealthCheck>("postgres", tags: new[] { "ready" })
    .AddCheck<TimescaleDbReadinessHealthCheck>("timescaledb", tags: new[] { "ready" })
    .AddCheck<AcquisitionReadinessHealthCheck>("acquisition", tags: new[] { "ready" })
    .AddCheck<AcquisitionIngestReadinessHealthCheck>("acquisition-ingest", tags: new[] { "ready" })
    .AddCheck<RedisReadinessHealthCheck>("redis", tags: new[] { "ready" })
    .AddCheck<BackgroundWorkerReadinessHealthCheck>("background-workers", tags: new[] { "ready" });

if (observability.TracingEnabled)
{
    builder.Services.AddOpenTelemetry()
        .ConfigureResource(resource => resource.AddService(
            serviceName: observability.ServiceName,
            serviceVersion: observability.ServiceVersion))
        .WithTracing(tracing =>
        {
            tracing.AddAspNetCoreInstrumentation(options =>
            {
                options.RecordException = true;
                options.Filter = httpContext => !httpContext.Request.Path.StartsWithSegments(observability.HealthLivePath) &&
                                                !httpContext.Request.Path.StartsWithSegments(observability.HealthReadyPath) &&
                                                !httpContext.Request.Path.StartsWithSegments(observability.PrometheusPath);
            });
            tracing.AddHttpClientInstrumentation();

            if (!string.IsNullOrWhiteSpace(observability.OtlpEndpoint))
            {
                tracing.AddOtlpExporter(exporter => exporter.Endpoint = new Uri(observability.OtlpEndpoint));
            }
        });
}

builder.Services.AddControllers();
builder.Services.AddSignalR().AddStackExchangeRedis(redisConnectionString, options =>
{
    options.Configuration.ChannelPrefix = RedisChannel.Literal("bakery-live-signalr");
});
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost;
    options.ForwardLimit = 1;
});

builder.Services.AddHsts(options =>
{
    options.Preload = true;
    options.IncludeSubDomains = true;
    options.MaxAge = TimeSpan.FromDays(365);
});

builder.Services.AddProblemDetails(options =>
{
    options.CustomizeProblemDetails = ctx =>
    {
        ctx.ProblemDetails.Extensions["traceId"] = Activity.Current?.Id ?? ctx.HttpContext.TraceIdentifier;
    };
});

var allowedOrigins = (builder.Configuration.GetValue<string>("ALLOWED_ORIGINS") ?? string.Empty)
    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

builder.Services.AddCors(opt =>
{
    opt.AddPolicy("web", p =>
    {
        p.AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials();

        if (builder.Environment.IsDevelopment())
        {
            p.SetIsOriginAllowed(_ => true);
        }
        else if (allowedOrigins.Length > 0)
        {
            p.WithOrigins(allowedOrigins);
        }
        else
        {
            // Fail closed for browser clients when production origins are not configured.
            p.SetIsOriginAllowed(_ => false);
        }
    });
});

// Basic rate limiting (safe default)
builder.Services.AddRateLimiter(options =>
{
    options.AddFixedWindowLimiter("fixed", o =>
    {
        o.PermitLimit = 200;
        o.Window = TimeSpan.FromMinutes(1);
        o.QueueProcessingOrder = QueueProcessingOrder.OldestFirst;
        o.QueueLimit = 50;
    });

    options.AddFixedWindowLimiter("CalibrationCommands", o =>
    {
        o.PermitLimit = 10;
        o.Window = TimeSpan.FromSeconds(10);
        o.QueueProcessingOrder = QueueProcessingOrder.OldestFirst;
        o.QueueLimit = 0;
    });

    options.AddConcurrencyLimiter("LlamaReasoningCalls", o =>
    {
        o.PermitLimit = 1;
        o.QueueLimit = 2;
        o.QueueProcessingOrder = QueueProcessingOrder.OldestFirst;
    });
});

// JWT auth
var jwt = builder.Configuration.GetSection("Jwt").Get<JwtOptions>() ?? new JwtOptions();
var csrf = builder.Configuration.GetSection("Csrf").Get<CsrfOptions>() ?? new CsrfOptions();
var enterpriseAuth = builder.Configuration.GetSection("EnterpriseAuth").Get<EnterpriseAuthOptions>() ?? new EnterpriseAuthOptions();

if (builder.Environment.IsProduction() &&
    (string.IsNullOrWhiteSpace(jwt.Secret) ||
     jwt.Secret.Contains("CHANGE_ME", StringComparison.OrdinalIgnoreCase) ||
     Encoding.UTF8.GetByteCount(jwt.Secret) < 32))
{
    throw new InvalidOperationException("Jwt__Secret must be set to a strong production secret of at least 32 bytes.");
}

if (builder.Environment.IsProduction() && !jwt.RequireSecureRefreshCookie)
{
    throw new InvalidOperationException("Jwt__RequireSecureRefreshCookie must be true in Production.");
}

var edgeIngestOptions = builder.Configuration.GetSection("EdgeIngest").Get<EdgeApiKeyAuthenticationOptions>() ?? new EdgeApiKeyAuthenticationOptions();
if (builder.Environment.IsProduction() &&
    (string.IsNullOrWhiteSpace(edgeIngestOptions.ApiKey) ||
     edgeIngestOptions.ApiKey.Contains("CHANGE_ME", StringComparison.OrdinalIgnoreCase) ||
     edgeIngestOptions.ApiKey.Contains("REPLACE", StringComparison.OrdinalIgnoreCase) ||
     Encoding.UTF8.GetByteCount(edgeIngestOptions.ApiKey) < 32))
{
    throw new InvalidOperationException("EdgeIngest__ApiKey must be set to a non-placeholder production secret of at least 32 bytes.");
}

if (builder.Environment.IsProduction() && csrf.Enabled && !csrf.RequireSecureCookie)
{
    throw new InvalidOperationException("Csrf__RequireSecureCookie must be true in Production.");
}

if (enterpriseAuth.OidcEnabled &&
    (string.IsNullOrWhiteSpace(enterpriseAuth.Authority) || string.IsNullOrWhiteSpace(enterpriseAuth.ClientId)))
{
    throw new InvalidOperationException("EnterpriseAuth OIDC is enabled but Authority or ClientId is missing.");
}

if (builder.Environment.IsProduction() && enterpriseAuth.OidcEnabled && string.IsNullOrWhiteSpace(enterpriseAuth.ClientSecret))
{
    throw new InvalidOperationException("EnterpriseAuth__ClientSecret must be configured when OIDC is enabled in Production.");
}

var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Secret));

var authBuilder = builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(opt =>
    {
        opt.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwt.Issuer,
            ValidAudience = jwt.Audience,
            IssuerSigningKey = key,
            NameClaimType = "email",
            RoleClaimType = ClaimTypes.Role,
            ClockSkew = TimeSpan.FromMinutes(1)
        };
        opt.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                var accessToken = context.Request.Query["access_token"].FirstOrDefault();
                var path = context.HttpContext.Request.Path;
                if (!string.IsNullOrWhiteSpace(accessToken) && path.StartsWithSegments("/live/hub"))
                {
                    context.Token = accessToken;
                }

                return Task.CompletedTask;
            }
        };
    })
    .AddScheme<EdgeApiKeyAuthenticationOptions, EdgeApiKeyAuthenticationHandler>(EdgeApiKeyAuthenticationDefaults.Scheme, options =>
    {
        builder.Configuration.GetSection("EdgeIngest").Bind(options);
    })
    .AddCookie(EnterpriseAuthConstants.ExternalCookieScheme, opt =>
    {
        opt.Cookie.Name = "bakery_enterprise_external";
        opt.Cookie.HttpOnly = true;
        opt.Cookie.SameSite = SameSiteMode.Lax;
        opt.Cookie.SecurePolicy = builder.Environment.IsProduction() ? CookieSecurePolicy.Always : CookieSecurePolicy.SameAsRequest;
        opt.ExpireTimeSpan = TimeSpan.FromMinutes(10);
        opt.SlidingExpiration = false;
    });

if (enterpriseAuth.OidcEnabled)
{
    authBuilder.AddOpenIdConnect(EnterpriseAuthConstants.OidcScheme, opt =>
    {
        opt.SignInScheme = EnterpriseAuthConstants.ExternalCookieScheme;
        opt.Authority = enterpriseAuth.Authority;
        opt.ClientId = enterpriseAuth.ClientId;
        opt.ClientSecret = enterpriseAuth.ClientSecret;
        opt.ResponseType = "code";
        opt.CallbackPath = enterpriseAuth.CallbackPath;
        opt.SaveTokens = false;
        opt.GetClaimsFromUserInfoEndpoint = true;
        opt.RequireHttpsMetadata = enterpriseAuth.RequireHttpsMetadata;
        opt.TokenValidationParameters.NameClaimType = "email";
        opt.TokenValidationParameters.RoleClaimType = ClaimTypes.Role;
        opt.Scope.Clear();
        foreach (var scope in enterpriseAuth.Scopes.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            opt.Scope.Add(scope);
    });
}

builder.Services.AddAuthorization(opt =>
{
    opt.AddPolicy("AdminOnly", p => p.RequireRole(UserRole.Admin.ToString()));
    opt.AddPolicy("OperatorOrAdmin", p => p.RequireRole(UserRole.Admin.ToString(), UserRole.Operator.ToString()));
    opt.AddPolicy("EdgeIngest", p => p
        .AddAuthenticationSchemes(EdgeApiKeyAuthenticationDefaults.Scheme)
        .RequireAuthenticatedUser()
        .RequireClaim("scope", "edge.ingest"));
});

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo { Title = "Bakery API", Version = "v1" });
    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "JWT Authorization header using the Bearer scheme."
    });
    c.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" }
            },
            new string[] { }
        }
    });
});

var app = builder.Build();

app.UseExceptionHandler(errorApp =>
{
    errorApp.Run(async context =>
    {
        var exceptionFeature = context.Features.Get<IExceptionHandlerPathFeature>();
        var problemDetailsService = context.RequestServices.GetRequiredService<IProblemDetailsService>();
        var traceId = Activity.Current?.Id ?? context.TraceIdentifier;

        context.Response.StatusCode = StatusCodes.Status500InternalServerError;
        context.Response.ContentType = "application/problem+json";

        await problemDetailsService.WriteAsync(new ProblemDetailsContext
        {
            HttpContext = context,
            ProblemDetails = new ProblemDetails
            {
                Type = "https://tools.ietf.org/html/rfc9110#section-15.6.1",
                Title = "An unexpected error occurred.",
                Status = StatusCodes.Status500InternalServerError,
                Detail = app.Environment.IsDevelopment()
                    ? exceptionFeature?.Error.Message
                    : "The request could not be completed. Contact support with the trace id.",
                Extensions = { ["traceId"] = traceId }
            }
        });
    });
});

app.UseStatusCodePages(async statusCodeContext =>
{
    var httpContext = statusCodeContext.HttpContext;

    if (httpContext.Response.HasStarted || httpContext.Response.ContentLength.HasValue)
    {
        return;
    }

    var problemDetailsService = httpContext.RequestServices.GetRequiredService<IProblemDetailsService>();
    var statusCode = httpContext.Response.StatusCode;

    await problemDetailsService.WriteAsync(new ProblemDetailsContext
    {
        HttpContext = httpContext,
        ProblemDetails = new ProblemDetails
        {
            Type = $"https://tools.ietf.org/html/rfc9110#section-15.{statusCode / 100}.{statusCode % 100}",
            Title = ReasonPhrases.GetReasonPhrase(statusCode),
            Status = statusCode,
            Extensions = { ["traceId"] = Activity.Current?.Id ?? httpContext.TraceIdentifier }
        }
    });
});

if (app.Environment.IsProduction() && allowedOrigins.Length == 0)
{
    app.Logger.LogWarning("No ALLOWED_ORIGINS configured for production. Browser CORS requests will be blocked.");
}

app.UseForwardedHeaders();

if (app.Environment.IsProduction())
{
    app.UseHsts();
}

app.UseSerilogRequestLogging(options =>
{
    options.EnrichDiagnosticContext = (diagnosticContext, httpContext) =>
    {
        diagnosticContext.Set("TraceId", Activity.Current?.Id ?? httpContext.TraceIdentifier);
        diagnosticContext.Set("CorrelationId", httpContext.Items.TryGetValue(CorrelationIdMiddleware.HeaderName, out var value) ? value?.ToString() ?? string.Empty : httpContext.TraceIdentifier);
        diagnosticContext.Set("UserId", httpContext.User.FindFirstValue("email") ?? httpContext.User.Identity?.Name ?? string.Empty);
        diagnosticContext.Set("Path", httpContext.Request.Path.Value ?? string.Empty);
    };
});

app.UseMiddleware<CorrelationIdMiddleware>();
app.UseMiddleware<ApiVersionPrefixMiddleware>();

if (observability.MetricsEnabled)
{
    app.UseHttpMetrics();
}

app.UseCors("web");
app.UseMiddleware<CsrfProtectionMiddleware>();
app.UseRateLimiter();

if (app.Environment.IsDevelopment() && workerRuntime.ApiEnabled)
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseAuthentication();
app.UseAuthorization();

app.UseMiddleware<AuditMiddleware>();

app.MapHealthChecks(observability.HealthLivePath, new HealthCheckOptions
{
    Predicate = registration => registration.Tags.Contains("live"),
    ResponseWriter = WriteHealthCheckResponseAsync
}).AllowAnonymous();

app.MapHealthChecks(observability.HealthReadyPath, new HealthCheckOptions
{
    Predicate = registration => registration.Tags.Contains("ready"),
    ResponseWriter = WriteHealthCheckResponseAsync
}).AllowAnonymous();

if (observability.MetricsEnabled)
{
    app.MapMetrics(observability.PrometheusPath);
}

if (workerRuntime.ApiEnabled)
{
    app.MapHub<LiveHub>("/live/hub").RequireAuthorization("OperatorOrAdmin");
    app.MapControllers().RequireRateLimiting("fixed");
}
else
{
    app.Logger.LogInformation("Worker-only mode active; API controllers are not mapped. Health and metrics endpoints remain available.");
}


static Task WriteHealthCheckResponseAsync(HttpContext context, HealthReport report)
{
    context.Response.ContentType = "application/json";
    var payload = new
    {
        status = report.Status.ToString(),
        totalDurationMs = report.TotalDuration.TotalMilliseconds,
        traceId = Activity.Current?.Id ?? context.TraceIdentifier,
        checks = report.Entries.Select(entry => new
        {
            name = entry.Key,
            status = entry.Value.Status.ToString(),
            description = entry.Value.Description,
            durationMs = entry.Value.Duration.TotalMilliseconds,
            data = entry.Value.Data,
            error = entry.Value.Exception?.Message
        })
    };
    return context.Response.WriteAsync(JsonSerializer.Serialize(payload, new JsonSerializerOptions
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false
    }));
}

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    var startupLogger = scope.ServiceProvider
        .GetRequiredService<ILoggerFactory>()
        .CreateLogger("StartupSafety");

    var runMigrationsOnStartup = app.Configuration.GetValue<bool?>("DatabaseMigrations:RunOnStartup") ?? !app.Environment.IsProduction();
    if (runMigrationsOnStartup)
    {
        await DbMigrationService.ApplyAsync(db, app.Configuration, app.Environment, startupLogger);
    }
    else
    {
        await DbMigrationService.AssertNoPendingMigrationsAsync(db, app.Configuration, app.Environment, startupLogger);
    }

    // SeedService is intentionally fail-closed in Production and never resets or deletes users.
    await SeedService.EnsureSeedAsync(db, app.Configuration, app.Environment, startupLogger);
}

app.Run();
