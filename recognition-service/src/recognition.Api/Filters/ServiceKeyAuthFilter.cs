using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using recognition.Application.Common.Exceptions;

namespace recognition.Api.Filters;

public class ServiceKeyAuthFilter(string internalKey, ILogger<ServiceKeyAuthFilter> logger) : IEndpointFilter
{
    private const string KeyHeader = "X-Recognition-Service-Key";
    private readonly byte[] _keyHash = SHA256.HashData(Encoding.UTF8.GetBytes(internalKey));

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var httpContext = context.HttpContext;
        if (!httpContext.Request.Headers.TryGetValue(KeyHeader, out var supplied) ||
            supplied.Count != 1 ||
            !CryptographicOperations.FixedTimeEquals(_keyHash, SHA256.HashData(Encoding.UTF8.GetBytes(supplied.ToString()))))
        {
            return Results.Unauthorized();
        }

        try
        {
            return await next(context);
        }
        catch (ImageValidationException error)
        {
            return Results.BadRequest(new { error.Message });
        }
        catch (AiServiceException error)
        {
            logger.LogError(error, "AI service rejected recognition request. StatusCode: {StatusCode}, CorrelationId: {CorrelationId}",
                (int)error.StatusCode, httpContext.Request.Headers["X-Correlation-Id"].ToString());
            return Results.Json(new { error.Message }, statusCode: (int)error.StatusCode);
        }
        catch (HttpRequestException error)
        {
            logger.LogError(error, "AI service could not be reached. CorrelationId: {CorrelationId}",
                httpContext.Request.Headers["X-Correlation-Id"].ToString());
            return Results.Json(new { message = "Downstream engine is unavailable." }, statusCode: StatusCodes.Status502BadGateway);
        }
        catch (OperationCanceledException) when (!httpContext.RequestAborted.IsCancellationRequested)
        {
            logger.LogWarning("AI service request timed out. CorrelationId: {CorrelationId}",
                httpContext.Request.Headers["X-Correlation-Id"].ToString());
            return Results.Json(new { message = "Downstream engine timed out." }, statusCode: StatusCodes.Status504GatewayTimeout);
        }
        catch (InvalidDataException)
        {
            return Results.BadRequest(new { message = "Invalid or oversized upload." });
        }
        catch (Exception error) when (error is NpgsqlException or DbUpdateException)
        {
            logger.LogError(error, "Recognition database operation failed. CorrelationId: {CorrelationId}",
                httpContext.Request.Headers["X-Correlation-Id"].ToString());
            return Results.Json(new { message = "Recognition database is unavailable." }, statusCode: StatusCodes.Status503ServiceUnavailable);
        }
    }
}
