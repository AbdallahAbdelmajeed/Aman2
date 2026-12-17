using System.Reflection;
using System.Text;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using AmanAI.Api.Common.Audit;
using AmanAI.Api.Common.Auth;
using AmanAI.Api.Common.Errors;
using AmanAI.Api.Common.OpenApi;
using AmanAI.Api.Common.Options;
using AmanAI.Api.Common.Validation;
using AmanAI.Api.Data;
using AmanAI.Api.Data.Seed;
using AmanAI.Api.Domain.Entities;
using AmanAI.Api.Features.Admin;
using AmanAI.Api.Features.Alerts;
using AmanAI.Api.Features.Auth;
using AmanAI.Api.Features.Caregivers;
using AmanAI.Api.Features.Chat;
using AmanAI.Api.Features.Devices;
using AmanAI.Api.Features.EmergencyContacts;
using AmanAI.Api.Features.Ingest;
using AmanAI.Api.Features.Medications;
using AmanAI.Api.Features.Notifications;
using AmanAI.Api.Features.Patients;
using AmanAI.Api.Features.Places;
using AmanAI.Api.Features.PublicQr;
using AmanAI.Api.Features.SafeZones;
using AmanAI.Api.Features.Tracking;
using AmanAI.Api.Hubs;
using AmanAI.Api.Jobs;
using Asp.Versioning;
using FluentValidation;
using Hangfire;
using Hangfire.Dashboard;
using Hangfire.PostgreSql;
using Mapster;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

// ---------------------------------------------------------------- logging

builder.Host.UseSerilog((context, _, configuration) =>
{
    configuration
        .ReadFrom.Configuration(context.Configuration)
        .Enrich.FromLogContext()
        .Enrich.WithProperty("Application", "AmanAI.Api")
        .MinimumLevel.Information()
        .MinimumLevel.Override("Microsoft.AspNetCore", Serilog.Events.LogEventLevel.Warning)
        .MinimumLevel.Override("Microsoft.EntityFrameworkCore", Serilog.Events.LogEventLevel.Warning)
        .WriteTo.Console();

    var seqUrl = context.Configuration["Seq:Url"];
    if (!string.IsNullOrWhiteSpace(seqUrl))
    {
        configuration.WriteTo.Seq(seqUrl);
    }
});

// ---------------------------------------------------------------- options

builder.Services.Configure<JwtOptions>(builder.Configuration.GetSection(JwtOptions.SectionName));
builder.Services.Configure<IngestOptions>(builder.Configuration.GetSection(IngestOptions.SectionName));
builder.Services.Configure<MonitoringOptions>(builder.Configuration.GetSection(MonitoringOptions.SectionName));
builder.Services.Configure<ChatOptions>(builder.Configuration.GetSection(ChatOptions.SectionName));
builder.Services.Configure<PlacesOptions>(builder.Configuration.GetSection(PlacesOptions.SectionName));
builder.Services.Configure<SmtpOptions>(builder.Configuration.GetSection(SmtpOptions.SectionName));
builder.Services.Configure<TwilioOptions>(builder.Configuration.GetSection(TwilioOptions.SectionName));
builder.Services.Configure<FcmOptions>(builder.Configuration.GetSection(FcmOptions.SectionName));
builder.Services.Configure<PublicSiteOptions>(builder.Configuration.GetSection(PublicSiteOptions.SectionName));
builder.Services.Configure<SeedOptions>(builder.Configuration.GetSection(SeedOptions.SectionName));
builder.Services.Configure<PairingOptions>(builder.Configuration.GetSection(PairingOptions.SectionName));
builder.Services.Configure<AmanAI.Api.Common.Options.DataProtectionOptions>(
    builder.Configuration.GetSection(AmanAI.Api.Common.Options.DataProtectionOptions.SectionName));

var jwtOptions = builder.Configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>()
                 ?? new JwtOptions();

// The signing key never lives in a committed appsettings file. It comes from the
// environment (Jwt__Key), user-secrets, or the deployment's secret store, and the
// placeholder that used to sit in appsettings.json is rejected outright.
if (string.IsNullOrWhiteSpace(jwtOptions.Key))
{
    throw new InvalidOperationException(
        "Jwt:Key is not configured. Set the Jwt__Key environment variable (at least 32 characters).");
}

if (jwtOptions.Key.Length < 32)
{
    throw new InvalidOperationException(
        "Jwt:Key must be configured with at least 32 characters.");
}

if (string.Equals(jwtOptions.Key, JwtOptions.PlaceholderKey, StringComparison.Ordinal))
{
    throw new InvalidOperationException(
        "Jwt:Key is still the public development placeholder. Set Jwt__Key to a real secret before starting the API.");
}

builder.Services.AddSingleton(jwtOptions);
builder.Services.AddSingleton(TimeProvider.System);

// ---------------------------------------------------------------- data

var connectionString = builder.Configuration.GetConnectionString("Default")
                       ?? throw new InvalidOperationException(
                           "ConnectionStrings:Default is not configured.");

builder.Services.AddDbContext<AppDbContext>(options =>
{
    options.UseNpgsql(connectionString, npgsql =>
    {
        npgsql.UseNetTopologySuite();
        npgsql.MigrationsAssembly(typeof(AppDbContext).Assembly.GetName().Name);
    });
});

builder.Services.AddIdentityCore<AppUser>(options =>
    {
        options.Password.RequiredLength = 8;
        options.Password.RequireDigit = true;
        options.Password.RequireLowercase = true;
        options.Password.RequireUppercase = false;
        options.Password.RequireNonAlphanumeric = false;
        options.User.RequireUniqueEmail = true;
        options.SignIn.RequireConfirmedEmail = true;
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(10);
    })
    .AddRoles<IdentityRole<Guid>>()
    .AddEntityFrameworkStores<AppDbContext>()
    .AddDefaultTokenProviders();

// ---------------------------------------------------------------- security

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwtOptions.Issuer,
            ValidAudience = jwtOptions.Audience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtOptions.Key)),
            ClockSkew = TimeSpan.FromSeconds(30)
        };

        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                // SignalR cannot set an Authorization header from the browser,
                // so the access token is passed in the query string for hubs only.
                var accessToken = context.Request.Query["access_token"];
                if (!string.IsNullOrEmpty(accessToken) &&
                    context.HttpContext.Request.Path.StartsWithSegments("/hubs"))
                {
                    context.Token = accessToken;
                }

                return Task.CompletedTask;
            }
        };
    })
    .AddScheme<AuthenticationSchemeOptions, DeviceKeyAuthenticationHandler>(
        DeviceKeyAuthenticationHandler.SchemeName, _ => { });

builder.Services.AddAuthorizationBuilder()
    .AddPolicy("Admin", policy => policy.RequireRole("Admin"))
    .AddPolicy("Caregiver", policy => policy.RequireAuthenticatedUser());

// Data Protection keys are written to a directory that survives a restart (a mounted
// volume in containers). Without this every restart invalidated the stored QR ciphers.
var dataProtectionKeysPath = builder.Configuration["DataProtection:KeysPath"];
if (string.IsNullOrWhiteSpace(dataProtectionKeysPath))
{
    dataProtectionKeysPath = Path.Combine(AppContext.BaseDirectory, "data-protection-keys");
}

var keysDirectory = new DirectoryInfo(dataProtectionKeysPath);
try
{
    keysDirectory.Create();
}
catch (Exception exception)
{
    throw new InvalidOperationException(
        $"DataProtection:KeysPath '{dataProtectionKeysPath}' could not be created. " +
        "Point it at a writable, persistent directory.", exception);
}

builder.Services.AddDataProtection()
    .SetApplicationName("AmanAI")
    .PersistKeysToFileSystem(keysDirectory);

builder.Services.AddCors(options =>
{
    var origins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
                  ?? Array.Empty<string>();

    options.AddPolicy("web", policy =>
    {
        // An empty allow-list means no cross-origin access at all. There is deliberately
        // no "reflect any origin" fallback: combined with credentials it would let any
        // site read authenticated responses.
        policy.WithOrigins(origins);

        if (origins.Length > 0)
        {
            policy.AllowAnyHeader().AllowAnyMethod().AllowCredentials();
        }
    });
});

// ---------------------------------------------------------------- api surface

builder.Services
    .AddControllers(options =>
    {
        options.Filters.Add<ValidationFilter>();
    })
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
        options.JsonSerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
    });

builder.Services.AddHttpContextAccessor();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

builder.Services.AddValidatorsFromAssemblyContaining<Program>();
builder.Services.AddScoped<ValidationFilter>();
builder.Services.AddMapster();
TypeAdapterConfig.GlobalSettings.Scan(Assembly.GetExecutingAssembly());

builder.Services
    .AddApiVersioning(options =>
    {
        options.DefaultApiVersion = new ApiVersion(1, 0);
        options.AssumeDefaultVersionWhenUnspecified = true;
        options.ReportApiVersions = true;
        options.ApiVersionReader = new UrlSegmentApiVersionReader();
    })
    .AddApiExplorer(options =>
    {
        options.GroupNameFormat = "'v'VVV";
        options.SubstituteApiVersionInUrl = true;
    });

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "Aman AI API",
        Version = "v1",
        Description =
            "Backend for the Aman AI Alzheimer's care platform. " +
            "Caregiver endpoints authenticate with a Bearer JWT; device endpoints " +
            "(/api/v1/ingest/*) authenticate with the X-Device-Key header."
    });

    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "JWT access token from /api/v1/auth/login, without the 'Bearer ' prefix."
    });

    options.AddSecurityDefinition(DeviceKeyAuthenticationHandler.SchemeName, new OpenApiSecurityScheme
    {
        Name = DeviceKeyAuthenticationHandler.HeaderName,
        Type = SecuritySchemeType.ApiKey,
        In = ParameterLocation.Header,
        Description =
            "Provisioned device API key. Only the SHA-256 hash is stored server-side, and " +
            "only devices in the Active state authenticate."
    });

    options.OperationFilter<SecurityRequirementsOperationFilter>();
});

builder.Services.AddSignalR();

// ---------------------------------------------------------------- rate limiting

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

    // Every limiter is partitioned per client. One global bucket let a single caller
    // exhaust the allowance for everybody else.
    options.AddPolicy("auth", context => RateLimitPartition.GetFixedWindowLimiter(
        ApiRateLimits.ClientKey(context, "auth"),
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 10,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0,
            AutoReplenishment = true
        }));

    options.AddPolicy("ingest", context => RateLimitPartition.GetFixedWindowLimiter(
        ApiRateLimits.DeviceKey(context, "ingest"),
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 600,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0,
            AutoReplenishment = true
        }));

    options.AddPolicy("public", context => RateLimitPartition.GetFixedWindowLimiter(
        ApiRateLimits.ClientKey(context, "public"),
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 60,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0,
            AutoReplenishment = true
        }));

    options.AddPolicy("chat", context => RateLimitPartition.GetFixedWindowLimiter(
        ApiRateLimits.ClientKey(context, "chat"),
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 30,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0,
            AutoReplenishment = true
        }));

    options.AddPolicy(ApiRateLimits.ApiPolicy, context => RateLimitPartition.GetFixedWindowLimiter(
        ApiRateLimits.ClientKey(context, ApiRateLimits.ApiPolicy),
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 300,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0,
            AutoReplenishment = true
        }));

    // Pairing is the endpoint an attacker would hammer with guessed codes.
    options.AddPolicy(ApiRateLimits.PairPolicy, context => RateLimitPartition.GetFixedWindowLimiter(
        ApiRateLimits.ClientKey(context, ApiRateLimits.PairPolicy),
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 5,
            Window = TimeSpan.FromMinutes(5),
            QueueLimit = 0,
            AutoReplenishment = true
        }));

    options.OnRejected = async (context, cancellationToken) =>
    {
        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
        {
            context.HttpContext.Response.Headers.RetryAfter =
                ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString();
        }

        await ApiError.WriteAsync(
            context.HttpContext,
            StatusCodes.Status429TooManyRequests,
            ApiErrorCodes.TooManyRequests,
            "Too many requests",
            "Too many requests from this client. Retry after the interval in the Retry-After header.",
            cancellationToken);
    };
});

// ---------------------------------------------------------------- http clients

builder.Services.AddHttpClient(ChatService.HttpClientName);
builder.Services.AddHttpClient(PlacesService.HttpClientName);

// ---------------------------------------------------------------- application services

builder.Services.AddScoped<CurrentUser>();
builder.Services.AddScoped<PatientAccessService>();
builder.Services.AddScoped<JwtTokenService>();
builder.Services.AddScoped<AuditService>();

builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<PatientsService>();
builder.Services.AddScoped<CaregiversService>();
builder.Services.AddScoped<EmergencyContactsService>();
builder.Services.AddScoped<DevicesService>();
builder.Services.AddScoped<AdminService>();

builder.Services.AddSingleton<IIngestQueue, IngestQueue>();
builder.Services.AddHostedService<IngestWorker>();
builder.Services.AddScoped<IngestService>();
builder.Services.AddScoped<SosService>();
builder.Services.AddScoped<IngestBatchProcessor>();

builder.Services.AddScoped<TrackingService>();
builder.Services.AddScoped<SafeZonesService>();
builder.Services.AddScoped<GeofenceService>();

builder.Services.AddScoped<AlertsService>();
builder.Services.AddScoped<AlertNotificationService>();

builder.Services.AddScoped<MedicationsService>();
builder.Services.AddScoped<ChatService>();
builder.Services.AddScoped<PlacesService>();

builder.Services.AddScoped<QrTokenProtector>();
builder.Services.AddScoped<PublicQrService>();

builder.Services.AddScoped<TrackingNotifier>();

builder.Services.AddScoped<INotificationSender, FcmSender>();
builder.Services.AddScoped<INotificationSender, EmailSender>();
builder.Services.AddScoped<INotificationSender, SmsSender>();

builder.Services.AddScoped<NotificationDispatcherJob>();
builder.Services.AddScoped<NoSignalJob>();
builder.Services.AddScoped<SosEscalationJob>();
builder.Services.AddScoped<MedicationReminderJob>();
builder.Services.AddScoped<MedicationMissedJob>();
builder.Services.AddScoped<RetentionJob>();

// ---------------------------------------------------------------- background jobs

builder.Services.AddHangfire(configuration => configuration
    .SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
    .UseSimpleAssemblyNameTypeSerializer()
    .UseRecommendedSerializerSettings()
    .UsePostgreSqlStorage(storage => storage.UseNpgsqlConnection(connectionString)));

var hangfireEnabled = builder.Configuration.GetValue("Hangfire:Enabled", true);

if (hangfireEnabled)
{
    builder.Services.AddHangfireServer(options =>
    {
        options.WorkerCount = Math.Clamp(Environment.ProcessorCount, 2, 10);
    });
}

// ---------------------------------------------------------------- health checks

builder.Services.AddHealthChecks()
    .AddNpgSql(connectionString, name: "postgres", tags: new[] { "ready" });

var app = builder.Build();

// ---------------------------------------------------------------- pipeline

app.UseExceptionHandler();
app.UseSerilogRequestLogging();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/swagger/v1/swagger.json", "Aman AI API v1");
        options.RoutePrefix = "swagger";
    });
}

app.UseCors("web");
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapHub<TrackingHub>("/hubs/tracking");
app.MapHealthChecks("/health");

if (hangfireEnabled)
{
    app.UseHangfireDashboard("/hangfire", new DashboardOptions
    {
        Authorization = new[] { new HangfireDashboardAuthorizationFilter() },
        DashboardTitle = "Aman AI jobs"
    });

    using var scope = app.Services.CreateScope();
    var recurringJobs = scope.ServiceProvider.GetRequiredService<IRecurringJobManager>();
    recurringJobs.RegisterRecurringJobs();
}

// ---------------------------------------------------------------- database bootstrap

await BootstrapDatabaseAsync(app);

app.Run();

static async Task BootstrapDatabaseAsync(WebApplication app)
{
    var applyMigrations = app.Configuration.GetValue("Database:ApplyMigrations", false);
    var ensureCreated = app.Configuration.GetValue("Database:EnsureCreated", false);

    if (!applyMigrations && !ensureCreated)
    {
        return;
    }

    await using var scope = app.Services.CreateAsyncScope();
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    var logger = scope.ServiceProvider.GetRequiredService<ILogger<AppDbContext>>();

    try
    {
        if (applyMigrations)
        {
            await db.Database.MigrateAsync();
        }
        else
        {
            await db.Database.EnsureCreatedAsync();
        }

        await DbSeeder.SeedAsync(scope.ServiceProvider);
    }
    catch (Exception exception)
    {
        logger.LogError(exception,
            "Database bootstrap failed. Is PostgreSQL running and reachable?");

        // Asking for migrations is a promise that the schema is correct before serving
        // traffic. Half-started instances are how "the API is up but every query fails"
        // incidents begin, so this is fatal.
        if (applyMigrations)
        {
            throw;
        }
    }
}

public partial class Program
{
}
