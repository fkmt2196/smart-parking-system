using Microsoft.Extensions.Configuration;
using SmartParking.Application.Common.Security;

namespace SmartParking.Infrastructure.Services;

/// <summary>Địa chỉ Payment Service dùng chung cho mọi lời gọi từ Core (proxy PayOS, link đặt chỗ, thu tại quầy).</summary>
public static class PaymentServiceEndpoint
{
    public static string? Resolve(IConfiguration configuration) =>
        new[] { configuration["PAYMENT_SERVICE_URL"], configuration[$"{PaymentServiceSignature.SectionName}:BaseUrl"] }
            .FirstOrDefault(url => !string.IsNullOrWhiteSpace(url))?.Trim().TrimEnd('/');
}
