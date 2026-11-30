using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using System.Threading.RateLimiting;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Scalar.AspNetCore;
using Serilog;
using System.Text;
using WalletApp.API.Middleware;
using WalletApp.API.Services;
using WalletApp.Application;
using WalletApp.Application.Interfaces;
using WalletApp.Application.Services;
using WalletApp.Domain.Interfaces;
using WalletApp.Infrastructure;
using WalletApp.Infrastructure.Security.Services;

// ─── Bootstrap Serilog ────────────────────────────────────────────────────────
Log.Logger = new LoggerConfiguration()
    .WriteTo.Console()
    .CreateBootstrapLogger();

try
{
    Log.Information("Starting WalletApp API...");

    var builder = WebApplication.CreateBuilder(args);

    // ─── Fail fast on insecure production configuration ───────────────────────
    WalletApp.API.Configuration.ProductionConfigValidator.Validate(builder.Configuration, builder.Environment);

    // ─── Serilog ──────────────────────────────────────────────────────────────
    builder.Host.UseSerilog((ctx, services, config) =>
    {
        config
            .ReadFrom.Configuration(ctx.Configuration)
            .ReadFrom.Services(services)
            .Enrich.FromLogContext()
            .Enrich.WithMachineName()
            .Enrich.WithThreadId()
            .Enrich.WithCorrelationId()
            .WriteTo.Console(outputTemplate:
                "[{Timestamp:HH:mm:ss} {Level:u3}] [{CorrelationId}] {Message:lj}{NewLine}{Exception}")
            .WriteTo.File("logs/walletapp-.txt",
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 14);
    });

    // ─── Reverse Proxy / Forwarded Headers (Nginx, Traefik, Cloudflare, ALB) ─
    builder.Services.Configure<ForwardedHeadersOptions>(options =>
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        options.ForwardLimit = 1;

        var knownProxies = builder.Configuration.GetSection("ReverseProxy:KnownProxies").Get<string[]>();
        if (knownProxies is { Length: > 0 })
        {
            options.KnownProxies.Clear();
            foreach (var proxyIp in knownProxies)
            {
                if (System.Net.IPAddress.TryParse(proxyIp, out var parsedIp))
                    options.KnownProxies.Add(parsedIp);
            }
        }
        else if (builder.Configuration.GetValue("ReverseProxy:TrustForwardedHeaders", false))
        {
            options.KnownIPNetworks.Clear();
            options.KnownProxies.Clear();
        }
    });

    // ─── Application + Infrastructure Layers ─────────────────────────────────
    builder.Services.AddApplication();
    builder.Services.AddInfrastructure(builder.Configuration);

    // ─── Current User Provider ────────────────────────────────────────────────
    builder.Services.AddHttpContextAccessor();
    builder.Services.AddScoped<ICurrentUserProvider, CurrentUserProvider>();

    // ─── Application Services (registered in Application layer DI) ──────────
    builder.Services.AddScoped<IAuthService, AuthService>();
    builder.Services.AddScoped<IWalletService, WalletService>();
    builder.Services.AddScoped<IRemittanceService, RemittanceService>();
    builder.Services.AddScoped<IKycService, KycService>();
    builder.Services.AddScoped<ICardService, CardService>();
    builder.Services.AddScoped<ILedgerService, LedgerService>();
    builder.Services.AddScoped<IPaymentService, PaymentService>();
    builder.Services.AddScoped<IAdminService, AdminService>();
    builder.Services.AddScoped<IAmlService, AmlService>();

    // ─── Controllers ──────────────────────────────────────────────────────────
    builder.Services.AddControllers(options =>
    {
        options.Filters.Add<WalletApp.API.Filters.ApiResponseFilter>();
    });

    // ─── JWT Authentication (RS256) ───────────────────────────────────────────
    // Single RSA key shared between the token signer (TokenService) and this
    var rsaKeyProvider = new RsaKeyProvider(builder.Configuration);
    builder.Services.AddSingleton<IRsaKeyProvider>(rsaKeyProvider);

    builder.Services.AddAuthentication(options =>
    {
        options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
        options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
    })
    .AddJwtBearer();

    builder.Services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
        .Configure<IRsaKeyProvider>((options, keyProvider) =>
        {
            var jwtSettings = builder.Configuration.GetSection("JwtSettings");
            options.MapInboundClaims = false;
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = new RsaSecurityKey(keyProvider.GetRsa()),
                ValidateIssuer = true,
                ValidIssuer = jwtSettings["Issuer"] ?? builder.Configuration["Jwt:Issuer"] ?? "WalletApp",
                ValidateAudience = true,
                ValidAudience = jwtSettings["Audience"] ?? builder.Configuration["Jwt:Audience"] ?? "WalletAppClients",
                ValidateLifetime = true,
                ClockSkew = TimeSpan.Zero,
                RoleClaimType = "role",
                NameClaimType = "name"
            };

            // Reject tokens revoked at logout (jti blacklist) or user-wide revocation (password change/theft).
            options.Events = new JwtBearerEvents
            {
                OnTokenValidated = async ctx =>
                {
                    var blacklist = ctx.HttpContext.RequestServices
                        .GetRequiredService<WalletApp.Application.Interfaces.ITokenBlacklist>();

                    var jti = ctx.Principal?.FindFirst("jti")?.Value;
                    if (!string.IsNullOrEmpty(jti) && await blacklist.IsBlacklistedAsync(jti, ctx.HttpContext.RequestAborted))
                    {
                        ctx.Fail("This token has been revoked.");
                        return;
                    }

                    var sub = ctx.Principal?.FindFirst("sub")?.Value;
                    var iatClaim = ctx.Principal?.FindFirst("iat")?.Value;
                    if (Guid.TryParse(sub, out var userId) && long.TryParse(iatClaim, out var iatUnix))
                    {
                        if (await blacklist.IsUserRevokedAsync(userId, iatUnix, ctx.HttpContext.RequestAborted))
                        {
                            ctx.Fail("This token has been revoked.");
                            return;
                        }
                    }
                }
            };
        });

    builder.Services.AddAuthorization();

    // ─── Rate Limiting ────────────────────────────────────────────────────────
    builder.Services.AddRateLimiter(options =>
    {
        options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

        // Global per-IP limiter: protects the whole API (including /health and /health/ready) while exempting /health/live.
        options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
        {
            if (context.Request.Path.Equals("/health/live", StringComparison.OrdinalIgnoreCase))
            {
                return RateLimitPartition.GetNoLimiter("health-live");
            }

            var ip = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
            return RateLimitPartition.GetFixedWindowLimiter(ip, _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 100,
                Window = TimeSpan.FromMinutes(1),
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                QueueLimit = 0
            });
        });

        // Stricter named policy for sensitive auth/OTP endpoints (brute-force defense).
        options.AddPolicy("auth", context =>
        {
            var userId = context.User?.FindFirst("sub")?.Value;
            var ip = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
            var partitionKey = !string.IsNullOrEmpty(userId) ? $"{userId}:{ip}" : ip;
            return RateLimitPartition.GetFixedWindowLimiter(partitionKey, _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 10,
                Window = TimeSpan.FromMinutes(1),
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                QueueLimit = 0
            });
        });
    });

    // ─── OpenAPI + Scalar ─────────────────────────────────────────────────────
    builder.Services.AddOpenApi();

    // ─── Health Checks ────────────────────────────────────────────────────────
    var healthChecks = builder.Services.AddHealthChecks()
        .AddNpgSql(
            builder.Configuration.GetConnectionString("DefaultConnection")!,
            name: "postgres",
            tags: ["db", "ready"])
        .AddCheck<WalletApp.API.HealthChecks.SolanaRpcHealthCheck>(
            "solana-rpc",
            tags: ["blockchain", "ready"])
        // Functional round-trip — part of readiness (auth/cards depend on it).
        .AddCheck<WalletApp.API.HealthChecks.KeyVaultHealthCheck>(
            "key-vault",
            tags: ["security", "ready"])
        // Provider configuration checks — informational, NOT gating readiness.
        .AddCheck<WalletApp.API.HealthChecks.PayPalHealthCheck>(
            "paypal",
            tags: ["external", "payments"])
        .AddCheck<WalletApp.API.HealthChecks.MonCashHealthCheck>(
            "moncash",
            tags: ["external", "payments"])
        .AddCheck<WalletApp.API.HealthChecks.StripeHealthCheck>(
            "stripe",
            tags: ["external", "payments"])
        // Informational: probes the Ethereum RPC. Degraded (not Unhealthy) when unconfigured/
        // unreachable, and NOT tagged "ready", so a keyless/degraded ETH never fails readiness.
        .AddCheck<WalletApp.API.HealthChecks.EthereumRpcHealthCheck>(
            "ethereum-rpc",
            tags: ["blockchain", "external"]);

    // Redis is optional: only wired when a connection string is configured.
    var redisConnection = builder.Configuration.GetConnectionString("RedisConnection");
    if (!string.IsNullOrWhiteSpace(redisConnection))
    {
        healthChecks.AddCheck(
            "redis",
            new WalletApp.API.HealthChecks.RedisHealthCheck(redisConnection),
            tags: ["cache", "ready"]);
    }

    // ─── OpenTelemetry ────────────────────────────────────────────────────────
    builder.Services.AddOpenTelemetry()
        .ConfigureResource(r => r.AddService("WalletApp.API"))
        .WithTracing(tracing =>
        {
            tracing
                .AddAspNetCoreInstrumentation()
                .AddEntityFrameworkCoreInstrumentation()
                .AddConsoleExporter();
        })
        .WithMetrics(metrics =>
        {
            metrics
                .AddAspNetCoreInstrumentation()
                .AddConsoleExporter();
        });

    // ─── CORS ─────────────────────────────────────────────────────────────────
    builder.Services.AddCors(options =>
    {
        options.AddDefaultPolicy(policy =>
        {
            if (builder.Environment.IsDevelopment())
            {
                policy.AllowAnyOrigin()
                      .AllowAnyHeader()
                      .AllowAnyMethod();
            }
            else
            {
                var allowedOrigins = builder.Configuration.GetSection("AllowedOrigins").Get<string[]>()
                    ?? new[] { "https://app.walletapp.com" };
                policy.WithOrigins(allowedOrigins)
                      .AllowAnyHeader()
                      .AllowAnyMethod()
                      .AllowCredentials();
            }
        });
    });

    // ─── Build ────────────────────────────────────────────────────────────────
    var app = builder.Build();

    // ─── Auto-apply EF Core migrations on startup (Development or Database:AutoMigrate=true) ───
    var shouldMigrate = app.Environment.IsDevelopment() || app.Configuration.GetValue("Database:AutoMigrate", false);
    if (shouldMigrate)
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<WalletApp.Infrastructure.Data.ApplicationDbContext>();
        await db.Database.MigrateAsync();
        Log.Information("Database migrations applied.");
    }

    // ─── Optional Administrator bootstrap via .env (BootstrapAdmin:Email / Password) ───
    if (shouldMigrate || !string.IsNullOrWhiteSpace(app.Configuration["BootstrapAdmin:Email"]))
    {
        await BootstrapAdminInitializer.InitializeAsync(app.Services, app.Configuration);
    }

    // ─── Middleware Pipeline ──────────────────────────────────────────────────
    app.UseForwardedHeaders();
    app.UseMiddleware<GlobalExceptionMiddleware>();

    app.UseSerilogRequestLogging(options =>
    {
        options.MessageTemplate =
            "HTTP {RequestMethod} {RequestPath} responded {StatusCode} in {Elapsed:0.0000}ms";
    });

    if (app.Environment.IsDevelopment())
    {
        // Scalar replaces Swagger — available at /scalar
        app.MapOpenApi();
        app.MapScalarApiReference(options =>
        {
            options.Title = "WalletApp API";
            options.Theme = ScalarTheme.Purple;
            options.DefaultHttpClient = new(ScalarTarget.CSharp, ScalarClient.HttpClient);
        });
    }

    app.UseHttpsRedirection();

    // ─── HTTP Security Headers (OWASP / CWE-693 / CWE-1021 / CWE-116) ────────
    app.Use(async (context, next) =>
    {
        context.Response.Headers.Append("X-Content-Type-Options", "nosniff");
        context.Response.Headers.Append("X-Frame-Options", "DENY");
        context.Response.Headers.Append("Referrer-Policy", "strict-origin-when-cross-origin");
        context.Response.Headers.Append("X-Permitted-Cross-Domain-Policies", "none");
        context.Response.Headers.Append("Permissions-Policy", "camera=(), microphone=(), geolocation=()");
        await next();
    });

    app.UseCors();
    app.UseAuthentication();
    app.UseAuthorization();
    // Rate limiting runs after UseAuthentication so authenticated policies ("auth") can partition
    // by validated JWT "sub" + IP, while anonymous endpoints partition by IP.
    if (app.Configuration.GetValue("RateLimiting:Enabled", true))
    {
        app.UseRateLimiter();
    }
    app.UseMiddleware<IdempotencyMiddleware>();

    // ─── Endpoints ────────────────────────────────────────────────────────────
    app.MapControllers();

    // Aggregate health (all checks).
    app.MapHealthChecks("/health");

    // Liveness: process is up; runs no dependency checks.
    app.MapHealthChecks("/health/live", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
    {
        Predicate = _ => false
    });

    // Readiness: all dependencies tagged "ready" must be healthy.
    app.MapHealthChecks("/health/ready", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
    {
        Predicate = check => check.Tags.Contains("ready")
    });

    await app.RunAsync();
}
catch (Exception ex) when (ex is not HostAbortedException)
{
    Log.Fatal(ex, "WalletApp API terminated unexpectedly.");
}
finally
{
    Log.CloseAndFlush();
}
