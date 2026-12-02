using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using recognition.Application.Common.Interfaces;
using recognition.Application.DTOs;

namespace recognition.Infrastructure.Clients;

public class CoreContextClient(HttpClient client, IConfiguration configuration) : ICoreContextClient
{
    private const string InternalKeyHeader = "X-Recognition-Service-Key";

    // Lấy key từ config để gắn vào header cho internal endpoint
    private string? InternalKey => configuration["Recognition:InternalKey"]
        ?? Environment.GetEnvironmentVariable("RECOGNITION_INTERNAL_KEY");

    public async Task<bool> IsLotAvailableAsync(int lotId, bool requireActive, CancellationToken cancellationToken)
    {
        try
        {
            var response = await client.GetAsync($"api/v1/parking-lots/{lotId}", cancellationToken);
            if (!response.IsSuccessStatusCode) return false;

            if (!requireActive) return true;

            var json = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
            if (json.TryGetProperty("data", out var dataProp) && dataProp.TryGetProperty("isActive", out var nestedActiveProp))
                return nestedActiveProp.GetBoolean();
            if (json.TryGetProperty("isActive", out var activeProp))
                return activeProp.GetBoolean();

            return true;
        }
        catch
        {
            // Fail-open: cho phép tiếp tục khi Core offline.
            // Log warning được xử lý ở tầng gọi nếu cần.
            return true;
        }
    }

    public async Task<IReadOnlyList<OpenParkingSessionDto>> GetOpenSessionsAsync(int lotId, CancellationToken cancellationToken)
    {
        try
        {
            using var request = new HttpRequestMessage(
                HttpMethod.Get,
                $"api/internal/recognition-sessions/{lotId}");

            // Gắn internal key để Core xác thực đây là request từ recognition-service
            if (!string.IsNullOrWhiteSpace(InternalKey))
                request.Headers.TryAddWithoutValidation(InternalKeyHeader,
                    Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(InternalKey))).ToLowerInvariant());

            var response = await client.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode) return [];

            var sessions = await response.Content.ReadFromJsonAsync<List<OpenParkingSessionDto>>(cancellationToken);
            return sessions ?? [];
        }
        catch
        {
            return [];
        }
    }
}
