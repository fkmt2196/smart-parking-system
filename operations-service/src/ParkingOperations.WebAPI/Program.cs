using System.Security.Claims;
using System.Text;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using ParkingOperations.Application.Common.Interfaces;
using ParkingOperations.Application.Services;
using ParkingOperations.Infrastructure;
using ParkingOperations.Infrastructure.Clients;
using ParkingOperations.Infrastructure.Health;
using ParkingOperations.Infrastructure.Resilience;
using ParkingOperations.Infrastructure.Services;
using ParkingOperations.Persistence.Data;
using ParkingOperations.WebAPI.Health;

var builder = WebApplication.CreateBuilder(args);
// Railway deployments must never run with Development diagnostics, even if an
// old service variable overrides the container's default environment setting.
if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("RAILWAY_ENVIRONMENT_NAME")))
{
    builder.Environment.EnvironmentName = Microsoft.Extensions.Hosting.Environments.Production;
}

builder.Services.AddControllers().AddJsonOptions(options =>
    options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "Parking Operations API",
        Version = "v1",
        Description = "Parking operations and recognition APIs."
    });

    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Nhập JWT access token. Swagger sẽ tự thêm tiền tố Bearer."
    });

    options.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference
                {
                    Type = ReferenceType.SecurityScheme,
                    Id = "Bearer"
                }
            },
            Array.Empty<string>()
        }
    });
});

const long maxUploadSizeBytes = 10 * 1024 * 1024;
builder.Services.Configure<FormOptions>(options => options.MultipartBodyLengthLimit = maxUploadSizeBytes);
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = maxUploadSizeBytes + 64 * 1024);

var jwtIssuer = builder.Configuration["Jwt:Issuer"];
var jwtAudience = builder.Configuration["Jwt:Audience"];
var jwtSecret = builder.Configuration["Jwt:SecretKey"];
if (string.IsNullOrWhiteSpace(jwtIssuer) || string.IsNullOrWhiteSpace(jwtAudience) ||
    string.IsNullOrWhiteSpace(jwtSecret) || Encoding.UTF8.GetByteCount(jwtSecret) < 32)
    throw new InvalidOperationException("Operations Service requires the Core Jwt:Issuer, Jwt:Audience, and shared Jwt:SecretKey of at least 32 bytes.");

builder.Services.AddOperationsInfrastructure(builder.Configuration);
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.RequireHttpsMetadata = builder.Environment.IsProduction();
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwtIssuer,
            ValidateAudience = true,
            ValidAudience = jwtAudience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSecret)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.Zero,
            RoleClaimType = ClaimTypes.Role,
            NameClaimType = ClaimTypes.Name
        };
    });
builder.Services.AddAuthorization();

var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
builder.Services.AddCors(options => options.AddDefaultPolicy(policy =>
{
    if (allowedOrigins.Length > 0)
        policy.WithOrigins(allowedOrigins).WithMethods("GET", "POST", "OPTIONS")
            .WithHeaders("Authorization", "Content-Type", "Accept", "Idempotency-Key", "X-Correlation-Id");
}));

var recognitionUrl = builder.Configuration["Recognition:BaseUrl"] ?? "http://localhost:52468/";
var recognitionKey = builder.Configuration["Recognition:InternalKey"];
builder.Services.AddHttpClient<IRecognitionClient, RecognitionHttpClient>(client =>
{
    client.BaseAddress = new Uri(recognitionUrl);
    client.Timeout = TimeSpan.FromSeconds(75);
    if (!string.IsNullOrWhiteSpace(recognitionKey)) client.DefaultRequestHeaders.Add(RecognitionHttpClient.KeyHeader, recognitionKey);
}).AddDownstreamResilience(
    totalTimeout: TimeSpan.FromSeconds(75),
    attemptTimeout: TimeSpan.FromSeconds(70));

var coreUrl = builder.Configuration["CoreService:BaseUrl"] ?? builder.Configuration["CoreApi:BaseUrl"] ?? "http://localhost:5296/";
builder.Services.AddHttpClient<ICoreHttpClient, CoreHttpClient>(client =>
{
    client.BaseAddress = new Uri(coreUrl);
    client.Timeout = TimeSpan.FromSeconds(30);
}).AddDownstreamResilience();
builder.Services.AddHttpClient("RecognitionHealthProbe");
builder.Services.AddHealthChecks().AddCheck<RecognitionHealthCheck>("recognition-service", tags: ["ready"]);
builder.Services.AddSingleton<IFileValidationService, FileValidationService>();

var redisConn = builder.Configuration.GetConnectionString("Redis") ?? builder.Configuration["Redis:ConnectionString"];
if (!string.IsNullOrWhiteSpace(redisConn))
{
    builder.Services.AddStackExchangeRedisCache(options => options.Configuration = redisConn);
    builder.Services.AddSingleton<IIdempotencyCache, DistributedIdempotencyCache>();
}
else
{
    builder.Services.AddDistributedMemoryCache();
    builder.Services.AddSingleton<IIdempotencyCache, InMemoryIdempotencyCache>();
}

builder.Services.AddSingleton<IRecognitionRouteConfig, RecognitionRouteConfig>();
builder.Services.AddScoped<IRecognitionFacade, RecognitionFacade>();

var app = builder.Build();

// Ensure idempotent shift_assignments columns exist when deployed without manual EF migration.
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<OperationsDbContext>();
    if (db.Database.IsRelational())
    {
        try
        {
            await db.Database.ExecuteSqlRawAsync("""
                ALTER TABLE operations.shift_assignments ADD COLUMN IF NOT EXISTS status character varying(32) NOT NULL DEFAULT 'ASSIGNED';
                ALTER TABLE operations.shift_assignments ADD COLUMN IF NOT EXISTS clock_in_at_utc timestamp with time zone NULL;
                ALTER TABLE operations.shift_assignments ADD COLUMN IF NOT EXISTS clock_out_at_utc timestamp with time zone NULL;
                ALTER TABLE operations.shift_assignments ADD COLUMN IF NOT EXISTS system_cash_amount numeric(14,2) NULL;
                ALTER TABLE operations.shift_assignments ADD COLUMN IF NOT EXISTS handover_cash_amount numeric(14,2) NULL;
                ALTER TABLE operations.shift_assignments ADD COLUMN IF NOT EXISTS adjustment_amount numeric(14,2) NULL;
                ALTER TABLE operations.shift_assignments ADD COLUMN IF NOT EXISTS adjustment_note character varying(500) NULL;
                ALTER TABLE operations.shift_assignments ADD COLUMN IF NOT EXISTS verified_by bigint NULL;
                ALTER TABLE operations.shift_assignments ADD COLUMN IF NOT EXISTS verified_at timestamp with time zone NULL;
                ALTER TABLE operations.shift_assignments ADD COLUMN IF NOT EXISTS version integer NOT NULL DEFAULT 1;
                ALTER TABLE operations.shift_assignments ADD COLUMN IF NOT EXISTS removal_reason character varying(500) NULL;
                ALTER TABLE operations.shift_assignments ADD COLUMN IF NOT EXISTS removed_at_utc timestamp with time zone NULL;
                ALTER TABLE operations.shift_assignments ADD COLUMN IF NOT EXISTS removed_by bigint NULL;
                ALTER TABLE operations.shift_assignments ADD COLUMN IF NOT EXISTS assignment_note character varying(500) NULL;
                CREATE INDEX IF NOT EXISTS ix_shift_assignments_staff ON operations.shift_assignments (staff_id);
                """);
        }
        catch (Exception ex)
        {
            app.Logger.LogWarning(ex, "Could not verify operations.shift_assignments columns on startup.");
        }
    }
}

if (!app.Environment.IsDevelopment())
{
    // Never return exception details or request headers (which include bearer tokens) to clients.
    app.UseExceptionHandler(errorApp => errorApp.Run(async context =>
    {
        context.Response.StatusCode = StatusCodes.Status500InternalServerError;
        context.Response.ContentType = "application/json";
        await context.Response.WriteAsJsonAsync(new
        {
            code = "INTERNAL_ERROR",
            message = "An unexpected error occurred.",
            traceId = context.TraceIdentifier
        });
    }));
}
if (app.Environment.IsDevelopment() || app.Configuration.GetValue<bool>("Swagger:Enabled"))
{
    app.UseSwagger();
    app.UseSwaggerUI(options =>
        options.SwaggerEndpoint("/swagger/v1/swagger.json", "Parking Operations API v1"));
}
app.MapOperationsHealthChecks();
app.UseHttpsRedirection();
app.UseCors();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.Run();

public partial class Program { }
