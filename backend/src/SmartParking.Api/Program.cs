using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using SmartParking.Application;
using SmartParking.Application.Common.Interfaces;
using SmartParking.Application.Common.Options;
using SmartParking.Domain.Constants;
using SmartParking.Infrastructure;
using SmartParking.Persistence;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddMemoryCache();

// Add services to the container.
builder.Services.AddControllers();
builder.Services.AddHttpClient();
builder.Services.AddEndpointsApiExplorer();
var maxImageUploadSizeBytes = Math.Max(
    builder.Configuration.GetValue<long?>("Cloudinary:MaxUploadSizeBytes") ?? 10 * 1024 * 1024,
    builder.Configuration.GetValue<long?>("AiService:MaxUploadSizeBytes") ?? 10 * 1024 * 1024);
builder.Services.Configure<FormOptions>(options =>
    options.MultipartBodyLengthLimit = maxImageUploadSizeBytes + 64 * 1024);

// 1. Configure Options & Security Secret Validation
var jwtOptions = builder.Configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>() ?? new JwtOptions();
var securityOptions = builder.Configuration.GetSection(SecurityOptions.SectionName).Get<SecurityOptions>() ?? new SecurityOptions();

// In Production, FAIL STARTUP immediately if secrets are missing or weak
if (builder.Environment.IsProduction())
{
    if (string.IsNullOrWhiteSpace(jwtOptions.SecretKey) || Encoding.UTF8.GetByteCount(jwtOptions.SecretKey) < 32)
    {
        throw new InvalidOperationException("FATAL: Jwt:SecretKey must be configured in Production with at least 32 bytes (256 bits).");
    }

    if (string.IsNullOrWhiteSpace(securityOptions.OtpSecretKey) || Encoding.UTF8.GetByteCount(securityOptions.OtpSecretKey) < 32)
    {
        throw new InvalidOperationException("FATAL: Security:OtpSecretKey must be configured in Production with at least 32 bytes (256 bits).");
    }
}
else
{
    // In Development/Testing: if secrets are not set via User Secrets or environment,
    // generate transient in-memory cryptographic keys for this run (NEVER hardcode secrets in source files)
    if (string.IsNullOrWhiteSpace(jwtOptions.SecretKey) || Encoding.UTF8.GetByteCount(jwtOptions.SecretKey) < 32)
    {
        var randomBytes = new byte[32];
        RandomNumberGenerator.Fill(randomBytes);
        jwtOptions.SecretKey = Convert.ToBase64String(randomBytes);
        builder.Configuration["Jwt:SecretKey"] = jwtOptions.SecretKey;
    }

    if (string.IsNullOrWhiteSpace(securityOptions.OtpSecretKey) || Encoding.UTF8.GetByteCount(securityOptions.OtpSecretKey) < 32)
    {
        var randomBytes = new byte[32];
        RandomNumberGenerator.Fill(randomBytes);
        securityOptions.OtpSecretKey = Convert.ToBase64String(randomBytes);
        builder.Configuration["Security:OtpSecretKey"] = securityOptions.OtpSecretKey;
    }
}

// 2. Configure JWT Authentication
builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
})
.AddJwtBearer(options =>
{
    options.RequireHttpsMetadata = builder.Environment.IsProduction();
    options.SaveToken = true;
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true,
        ValidIssuer = string.IsNullOrWhiteSpace(jwtOptions.Issuer) ? "SmartParkingApi" : jwtOptions.Issuer,
        ValidateAudience = true,
        ValidAudience = string.IsNullOrWhiteSpace(jwtOptions.Audience) ? "SmartParkingClient" : jwtOptions.Audience,
        ValidateIssuerSigningKey = true,
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtOptions.SecretKey)),
        ValidateLifetime = true,
        ClockSkew = TimeSpan.Zero,
        RoleClaimType = ClaimTypes.Role,
        NameClaimType = ClaimTypes.Name
    };

    options.Events = new JwtBearerEvents
    {
        OnTokenValidated = async context =>
        {
            var db = context.HttpContext.RequestServices.GetRequiredService<IApplicationDbContext>();
            var userIdClaim = context.Principal?.FindFirst(ClaimTypes.NameIdentifier)?.Value
                ?? context.Principal?.FindFirst("sub")?.Value;

            if (string.IsNullOrWhiteSpace(userIdClaim) || !long.TryParse(userIdClaim, out var userId))
            {
                context.Fail("Mã định danh người dùng (UserId claim) không hợp lệ hoặc bị thiếu trong token.");
                return;
            }

            var user = await db.Users
                .AsNoTracking()
                .Include(u => u.Role)
                .FirstOrDefaultAsync(u => u.Id == userId, context.HttpContext.RequestAborted);

            if (user == null)
            {
                context.Fail("Tài khoản người dùng không tồn tại trong cơ sở dữ liệu.");
                return;
            }

            if (!user.IsActive)
            {
                context.Fail("Tài khoản người dùng đã bị vô hiệu hóa.");
                return;
            }

            if (user.Role == null || string.IsNullOrWhiteSpace(user.Role.Code))
            {
                context.Fail("Không thể xác định vai trò hợp lệ của người dùng.");
                return;
            }

            if (context.Principal?.Identity is ClaimsIdentity identity)
            {
                var roleClaims = identity.FindAll(ClaimTypes.Role).ToList();
                foreach (var rc in roleClaims)
                {
                    identity.RemoveClaim(rc);
                }
                identity.AddClaim(new Claim(ClaimTypes.Role, user.Role.Code));
            }
        }
    };
});

// 3. Configure Explicit Origin CORS Policy for Frontend (Song)
const string FrontendCorsPolicy = "FrontendCorsPolicy";
var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
    ?? builder.Configuration["Cors:AllowedOrigins"]?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
    ?? [];

builder.Services.AddCors(options =>
{
    options.AddPolicy(FrontendCorsPolicy, policy =>
    {
        if (allowedOrigins.Length > 0)
        {
            policy.WithOrigins(allowedOrigins)
                  .WithMethods("GET", "POST", "PUT", "PATCH", "DELETE", "OPTIONS")
                  .WithHeaders("Authorization", "Content-Type", "Accept", "Origin", "X-Requested-With")
                  .DisallowCredentials();
        }
    });
});

// 4. Configure Role-based Authorization
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy(Roles.Admin, policy => policy.RequireRole(Roles.Admin));
    options.AddPolicy(Roles.Manager, policy => policy.RequireRole(Roles.Manager));
    options.AddPolicy(Roles.Staff, policy => policy.RequireRole(Roles.Staff));
    options.AddPolicy(Roles.User, policy => policy.RequireRole(Roles.User));
});

// 4. Configure Partitioned Rate Limiting (Per-IP partition against brute force and DDoS)
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = async (context, cancellationToken) =>
    {
        context.HttpContext.Response.ContentType = "application/json";
        await context.HttpContext.Response.WriteAsync(
            "{\"message\":\"Bạn đã gửi quá nhiều yêu cầu. Vui lòng thử lại sau ít phút.\"}",
            cancellationToken);
    };

    // Login policy: 10 requests / 1 minute per IP
    options.AddPolicy("login-rate-limit", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            httpContext.Connection.RemoteIpAddress?.ToString() ?? "anonymous",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 10,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));

    // Register policy: 5 requests / 1 minute per IP
    options.AddPolicy("register-rate-limit", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            httpContext.Connection.RemoteIpAddress?.ToString() ?? "anonymous",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 5,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));

    // Verify email policy: 10 requests / 1 minute per IP
    options.AddPolicy("verify-rate-limit", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            httpContext.Connection.RemoteIpAddress?.ToString() ?? "anonymous",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 10,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));

    // Resend verification policy: 3 requests / 1 minute per IP
    options.AddPolicy("resend-rate-limit", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            httpContext.Connection.RemoteIpAddress?.ToString() ?? "anonymous",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 3,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));
});

// 5. Configure Swagger / OpenAPI with JWT Bearer
builder.Services.AddSwaggerGen(options =>
{
    // The management API and the 3D viewer each define their own ParkingSlotDto.
    options.CustomSchemaIds(type => type.FullName?.Replace("+", ".") ?? type.Name);

    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "Smart Parking API",
        Version = "v1",
        Description = "API Foundation and Accounts Subsystem for Smart Parking System - FPT Software OJT"
    });

    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "Bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Nhập JWT Bearer token theo định dạng: Bearer {token}"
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

// Configure ASP.NET Core Health Checks
builder.Services.AddHealthChecks();

// Register Clean Architecture layers
builder.Services.AddApplicationServices();
builder.Services.AddParkingPersistence(builder.Configuration);
builder.Services.AddInfrastructureServices(builder.Configuration);
builder.Services.AddHostedService<SmartParking.Api.HostedServices.BookingNoShowExpirationService>();
builder.Services.AddHostedService<SmartParking.Api.HostedServices.ParkingPassExpirationWorker>();

var app = builder.Build();

// Linked viewer files are copied to the output wwwroot when building the API.
var outputWebRoot = Path.Combine(AppContext.BaseDirectory, "wwwroot");
if (Directory.Exists(outputWebRoot))
{
    app.Environment.WebRootFileProvider = new CompositeFileProvider(
        app.Environment.WebRootFileProvider, new PhysicalFileProvider(outputWebRoot));
}

// Configure the HTTP request pipeline.
app.UseDefaultFiles();
app.UseStaticFiles();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/swagger/v1/swagger.json", "Smart Parking API v1");
        options.RoutePrefix = "swagger";
    });
}

app.UseHttpsRedirection();

app.UseCors(FrontendCorsPolicy);

app.UseRateLimiter();

app.UseAuthentication();
app.UseAuthorization();

// Map Health Check endpoint at /health (No auth required for local health check)
app.MapHealthChecks("/health");

// Proxy operations service requests to decouple frontend from CORS / mixed-content
app.Map("/api/v1/operations/{**path}", async (HttpContext context, IHttpClientFactory httpClientFactory, IConfiguration configuration) =>
{
    var operationsBaseUrl = configuration["OperationsApi:BaseUrl"] ?? "http://localhost:5174";
    var targetUri = new Uri($"{operationsBaseUrl.TrimEnd('/')}{context.Request.Path}{context.Request.QueryString}");

    var client = httpClientFactory.CreateClient();
    using var requestMessage = new HttpRequestMessage(new HttpMethod(context.Request.Method), targetUri);

    foreach (var header in context.Request.Headers)
    {
        if (!header.Key.StartsWith(':') && !header.Key.Equals("Host", StringComparison.OrdinalIgnoreCase))
        {
            requestMessage.Headers.TryAddWithoutValidation(header.Key, header.Value.ToArray());
        }
    }

    if (context.Request.ContentLength > 0 || context.Request.ContentType != null)
    {
        requestMessage.Content = new StreamContent(context.Request.Body);
        if (context.Request.ContentType != null)
            requestMessage.Content.Headers.ContentType = System.Net.Http.Headers.MediaTypeHeaderValue.Parse(context.Request.ContentType);
    }

    try
    {
        using var responseMessage = await client.SendAsync(requestMessage, HttpCompletionOption.ResponseHeadersRead, context.RequestAborted);
        context.Response.StatusCode = (int)responseMessage.StatusCode;
        foreach (var header in responseMessage.Headers)
        {
            context.Response.Headers[header.Key] = header.Value.ToArray();
        }
        foreach (var header in responseMessage.Content.Headers)
        {
            context.Response.Headers[header.Key] = header.Value.ToArray();
        }
        context.Response.Headers.Remove("transfer-encoding");
        await responseMessage.Content.CopyToAsync(context.Response.Body, context.RequestAborted);
    }
    catch (HttpRequestException)
    {
        context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        context.Response.ContentType = "application/json";
        await context.Response.WriteAsync("{\"message\":\"Operations Service (cổng 5174) hiện chưa khởi động hoặc chưa sẵn sàng. Hãy chạy Operations Service để sử dụng tính năng này.\"}");
    }
});

app.MapControllers();
app.MapGet("/", () => Results.Redirect("/app/"));
app.MapFallbackToFile("/app/{*path:nonfile}", "app/index.html");

// Execute safe idempotent Admin Bootstrap on startup
using (var scope = app.Services.CreateScope())
{
    try
    {
        var adminBootstrap = scope.ServiceProvider.GetRequiredService<IAdminBootstrapService>();
        await adminBootstrap.BootstrapAdminAsync();
    }
    catch (Exception ex)
    {
        var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();
        logger.LogWarning(ex, "Admin bootstrap did not execute during application startup.");
    }
}

app.Run();

// Partial Program class declaration for WebApplicationFactory in integration tests
public partial class Program { }
