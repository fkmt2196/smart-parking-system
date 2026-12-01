using System.Text;
using Microsoft.AspNetCore.Http.Features;
using recognition.Api.Endpoints;
using recognition.Api.Filters;
using recognition.Infrastructure;

LoadDotEnv();

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var internalKey = builder.Configuration["Recognition:InternalKey"] ?? Environment.GetEnvironmentVariable("RECOGNITION_INTERNAL_KEY");
if (string.IsNullOrWhiteSpace(internalKey) || Encoding.UTF8.GetByteCount(internalKey) < 32)
    throw new InvalidOperationException("Recognition:InternalKey requires at least 32 bytes.");

const long maxBytes = 10 * 1024 * 1024;
builder.Services.Configure<FormOptions>(options => options.MultipartBodyLengthLimit = maxBytes);
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = maxBytes + 64 * 1024);

builder.Services.AddRecognitionInfrastructure(builder.Configuration);

var app = builder.Build();

app.UseSwagger();
app.UseSwaggerUI(c =>
{
    c.SwaggerEndpoint("/swagger/v1/swagger.json", "Recognition Service v1");
    c.RoutePrefix = "swagger";
});

app.MapGet("/health", () => Results.Ok(new { status = "Healthy", service = "Recognition Service" }));

var recognitionGroup = app.MapGroup("/internal/recognition");
recognitionGroup.AddEndpointFilterFactory((routeHandlerContext, next) =>
{
    var loggerFactory = routeHandlerContext.ApplicationServices.GetRequiredService<ILoggerFactory>();
    var logger = loggerFactory.CreateLogger<ServiceKeyAuthFilter>();
    var filter = new ServiceKeyAuthFilter(internalKey, logger);
    return invocationContext => filter.InvokeAsync(invocationContext, next);
});
recognitionGroup.MapRecognitionEndpoints();

app.Run();

static void LoadDotEnv()
{
    // Prefer the .env closest to the service binary, even when launched from the repo root.
    foreach (var startPath in new[] { AppContext.BaseDirectory, Directory.GetCurrentDirectory() })
    {
        var directory = new DirectoryInfo(startPath);
        while (directory is not null)
        {
            var envPath = Path.Combine(directory.FullName, ".env");
            if (File.Exists(envPath))
            {
                foreach (var rawLine in File.ReadLines(envPath))
                {
                    var line = rawLine.Trim();
                    if (line.Length == 0 || line.StartsWith('#')) continue;
                    var separator = line.IndexOf('=');
                    if (separator <= 0) continue;

                    var name = line[..separator].Trim();
                    var value = line[(separator + 1)..].Trim();
                    if (value.Length >= 2 &&
                        ((value[0] == '"' && value[^1] == '"') || (value[0] == '\'' && value[^1] == '\'')))
                        value = value[1..^1];

                    if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(name)))
                        Environment.SetEnvironmentVariable(name, value);
                }
                return;
            }

            directory = directory.Parent;
        }
    }
}
