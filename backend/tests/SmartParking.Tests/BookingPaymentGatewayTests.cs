using System.Net;
using System.Text;
using Microsoft.Extensions.Configuration;
using SmartParking.Application.Common.Interfaces;
using SmartParking.Infrastructure.Services;
using Xunit;

namespace SmartParking.Tests;

public class BookingPaymentGatewayTests
{
    private const string Receipt = """{"invoiceId":"INV-1","transactionRef":"CASH-1","totalFee":35000,"amountPaid":35000}""";

    [Theory]
    [InlineData("https://payment.test/", null, "https://payment.test")]
    [InlineData(null, "https://fallback.test", "https://fallback.test")]
    [InlineData("https://payment.test", "https://stale.test", "https://payment.test")]
    [InlineData("", "", "http://localhost:5183")]
    public async Task CounterPayment_UsesTheSameAddressAsThePayOSProxy(string? serviceUrl, string? baseUrl, string expected)
    {
        var handler = new StubHandler(HttpStatusCode.OK, Receipt);

        await Gateway(handler, serviceUrl, baseUrl)
            .RecordCounterPaymentAsync(1, null, "37C37544", DateTime.UtcNow.AddHours(-1), 0m);

        Assert.Equal($"{expected}/api/billing/internal/counter-payment", handler.RequestUri!.ToString());
    }

    [Fact]
    public async Task CounterPayment_Rejected_ReportsStatusAndPaymentMessage()
    {
        var handler = new StubHandler(HttpStatusCode.Unauthorized, """{"message":"Chữ ký Core không hợp lệ."}""");

        var error = await Assert.ThrowsAsync<PaymentGatewayException>(() => Gateway(handler, "https://payment.test", null)
            .RecordCounterPaymentAsync(1, null, "37C37544", DateTime.UtcNow.AddHours(-1), 0m));

        Assert.Equal("Payment Service từ chối (HTTP 401). Chữ ký Core không hợp lệ.", error.Message);
    }

    [Fact]
    public async Task CounterPayment_ServerError_DoesNotExposeRawBody()
    {
        var handler = new StubHandler(HttpStatusCode.InternalServerError, "Npgsql.PostgresException: column does not exist");

        var error = await Assert.ThrowsAsync<PaymentGatewayException>(() => Gateway(handler, "https://payment.test", null)
            .RecordCounterPaymentAsync(1, null, "37C37544", DateTime.UtcNow.AddHours(-1), 0m));

        Assert.Equal("Payment Service từ chối (HTTP 500).", error.Message);
    }

    [Fact]
    public async Task CounterQr_CallsSignedEndpoints_AndReadsTheStatus()
    {
        var handler = new StubHandler(HttpStatusCode.OK,
            """{"status":"PENDING","totalFee":35000,"amountDue":35000,"checkoutUrl":"https://pay.test/qr"}""");
        var gateway = Gateway(handler, "https://payment.test", null);

        var created = await gateway.CreateCounterQrAsync(1, null, "37C37544", DateTime.UtcNow.AddHours(-1), 0m);
        Assert.Equal("https://payment.test/api/billing/internal/counter-qr", handler.RequestUri!.ToString());
        Assert.Equal("https://pay.test/qr", created.CheckoutUrl);

        await gateway.GetCounterQrAsync(1);
        Assert.Equal("https://payment.test/api/billing/internal/counter-qr/status", handler.RequestUri!.ToString());
    }

    [Fact]
    public async Task CounterQuote_ReadsTheFeeFromPayment()
    {
        var handler = new StubHandler(HttpStatusCode.OK,
            """{"totalFee":15000,"amountDue":0,"prepaidAmount":50000,"graceMinutes":15}""");

        var quote = await Gateway(handler, "https://payment.test", null)
            .GetCounterQuoteAsync(1, 2, "37C37544", DateTime.UtcNow.AddHours(-1), 50000m);

        Assert.Equal("https://payment.test/api/billing/internal/counter-quote", handler.RequestUri!.ToString());
        Assert.Equal((15000m, 0m), (quote.TotalFee, quote.AmountDue));
    }

    private static BookingPaymentGateway Gateway(StubHandler handler, string? serviceUrl, string? baseUrl) =>
        new(new StubFactory(handler), new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["PAYMENT_SERVICE_URL"] = serviceUrl,
            ["PaymentService:BaseUrl"] = baseUrl,
            ["PaymentService:SharedSecret"] = new string('k', 48)
        }).Build());

    private sealed class StubFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    private sealed class StubHandler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public Uri? RequestUri { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestUri = request.RequestUri;
            return Task.FromResult(new HttpResponseMessage(status)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json")
            });
        }
    }
}
