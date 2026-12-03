using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using SmartParking.Application.Common.Interfaces;
using SmartParking.Domain.Constants;
using SmartParking.Persistence.Data;

namespace SmartParking.Tests;

public sealed class SubscriptionPlanApiTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;

    public SubscriptionPlanApiTests(CustomWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task AdminCanCreateAndPublishPlanWithoutCurrencyOrEffectiveDates()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SmartParkingDbContext>();
        var admin = db.Users.Find(9001L)!;
        var token = scope.ServiceProvider.GetRequiredService<ITokenService>()
            .GenerateAccessToken(admin, Roles.Admin);
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var startedAt = DateTime.UtcNow;
        var response = await client.PostAsJsonAsync("/api/v1/subscription-plans", new
        {
            code = $"TEST-{Guid.NewGuid():N}",
            name = "Gói kiểm thử 3 tháng",
            lotId = 1,
            termMonths = 3,
            priceAmount = 150000m
        });
        var finishedAt = DateTime.UtcNow;

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var plan = body.RootElement.GetProperty("data");
        Assert.Equal("VND", plan.GetProperty("currency").GetString());
        Assert.Equal(3, plan.GetProperty("termMonths").GetInt32());
        Assert.Equal(150000m, plan.GetProperty("priceAmount").GetDecimal());
        Assert.InRange(plan.GetProperty("effectiveFromUtc").GetDateTime(), startedAt, finishedAt);
        Assert.Equal(JsonValueKind.Null, plan.GetProperty("effectiveToUtc").ValueKind);

        var planId = plan.GetProperty("id").GetInt64();
        var approval = await client.PostAsync($"/api/v1/subscription-plans/{planId}/approve", content: null);
        Assert.Equal(HttpStatusCode.OK, approval.StatusCode);

        using var publicClient = _factory.CreateClient();
        var catalogResponse = await publicClient.GetAsync("/api/v1/subscription-plans?lotId=1");
        Assert.Equal(HttpStatusCode.OK, catalogResponse.StatusCode);
        using var catalogBody = JsonDocument.Parse(await catalogResponse.Content.ReadAsStringAsync());
        var publishedPlan = catalogBody.RootElement.GetProperty("data").EnumerateArray()
            .Single(item => item.GetProperty("id").GetInt64() == planId);
        Assert.Equal("VND", publishedPlan.GetProperty("currency").GetString());
        Assert.Equal(3, publishedPlan.GetProperty("termMonths").GetInt32());
        Assert.Equal(150000m, publishedPlan.GetProperty("priceAmount").GetDecimal());
    }

    [Fact]
    public async Task AdminCannotCreatePlanWithPayOsIncompatiblePrice()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SmartParkingDbContext>();
        var admin = db.Users.Find(9001L)!;
        var token = scope.ServiceProvider.GetRequiredService<ITokenService>()
            .GenerateAccessToken(admin, Roles.Admin);
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await client.PostAsJsonAsync("/api/v1/subscription-plans", new
        {
            code = $"TEST-{Guid.NewGuid():N}",
            name = "Gói giá không hợp lệ",
            lotId = 1,
            termMonths = 1,
            priceAmount = 100000000.5m
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("INVALID_PLAN", body.RootElement.GetProperty("code").GetString());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(13)]
    public async Task AdminCannotCreatePlanOutsideSupportedTermRange(int termMonths)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SmartParkingDbContext>();
        var admin = db.Users.Find(9001L)!;
        var token = scope.ServiceProvider.GetRequiredService<ITokenService>()
            .GenerateAccessToken(admin, Roles.Admin);
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await client.PostAsJsonAsync("/api/v1/subscription-plans", new
        {
            code = $"TEST-{Guid.NewGuid():N}",
            name = "Gói sai thời hạn",
            lotId = 1,
            termMonths,
            priceAmount = 150000m
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("INVALID_PLAN", body.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task AdminCanRetireApprovedPlanAndRemoveItFromPublicCatalog()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SmartParkingDbContext>();
        var admin = db.Users.Find(9001L)!;
        var token = scope.ServiceProvider.GetRequiredService<ITokenService>()
            .GenerateAccessToken(admin, Roles.Admin);
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var code = $"TEST-{Guid.NewGuid():N}";
        var createResponse = await client.PostAsJsonAsync("/api/v1/subscription-plans", new
        {
            code,
            name = "Gói cần ngừng bán",
            lotId = 1,
            termMonths = 1,
            priceAmount = 150000m
        });
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        using var createdBody = JsonDocument.Parse(await createResponse.Content.ReadAsStringAsync());
        var planId = createdBody.RootElement.GetProperty("data").GetProperty("id").GetInt64();

        var approval = await client.PostAsync($"/api/v1/subscription-plans/{planId}/approve", content: null);
        Assert.Equal(HttpStatusCode.OK, approval.StatusCode);

        var retire = await client.PostAsync($"/api/v1/subscription-plans/{planId}/retire", content: null);
        Assert.Equal(HttpStatusCode.OK, retire.StatusCode);
        using var retiredBody = JsonDocument.Parse(await retire.Content.ReadAsStringAsync());
        Assert.Equal("RETIRED", retiredBody.RootElement.GetProperty("data").GetProperty("status").GetString());

        using var publicClient = _factory.CreateClient();
        var catalogResponse = await publicClient.GetAsync("/api/v1/subscription-plans?lotId=1");
        Assert.Equal(HttpStatusCode.OK, catalogResponse.StatusCode);
        using var catalogBody = JsonDocument.Parse(await catalogResponse.Content.ReadAsStringAsync());
        Assert.DoesNotContain(
            catalogBody.RootElement.GetProperty("data").EnumerateArray(),
            item => item.GetProperty("id").GetInt64() == planId);
    }
}
