using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SmartParking.Application.Common.Interfaces;
using SmartParking.Domain.Constants;
using SmartParking.Domain.Entities;
using SmartParking.Persistence.Data;

namespace SmartParking.Tests;

public sealed class AdminMonthlyPassesApiTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;

    public AdminMonthlyPassesApiTests(CustomWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task AdminCanListAndSuspendAnActivePass()
    {
        long passId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SmartParkingDbContext>();
            var owner = await db.Users.SingleAsync(x => x.Id == 9004L);
            var lot = await db.ParkingLots.SingleAsync(x => x.Id == 1);
            var vehicle = new Vehicle
            {
                UserId = owner.Id,
                PlateNumber = $"51A-{Guid.NewGuid():N}"[..12],
                IsActive = true
            };
            var plan = new SubscriptionPlan
            {
                Code = $"TEST-{Guid.NewGuid():N}",
                Name = "Gói kiểm thử",
                LotId = lot.Id,
                Lot = lot,
                TermMonths = 1,
                PriceAmount = 100000m,
                Currency = "VND",
                EffectiveFromUtc = DateTime.UtcNow.AddDays(-1),
                Status = "APPROVED",
                CreatedBy = 9001L
            };
            db.Vehicles.Add(vehicle);
            db.SubscriptionPlans.Add(plan);
            await db.SaveChangesAsync();

            var pass = new ParkingPass
            {
                OwnerUserId = owner.Id,
                Owner = owner,
                VehicleId = vehicle.Id,
                Vehicle = vehicle,
                PlanId = plan.Id,
                Plan = plan,
                PlanVersion = plan.Version,
                LotId = lot.Id,
                StartsAtUtc = DateTime.UtcNow.AddDays(-1),
                EndsAtUtc = DateTime.UtcNow.AddDays(29),
                Status = "ACTIVE",
                PriceAmount = plan.PriceAmount,
                Currency = plan.Currency,
                IdempotencyKey = $"admin-list-test-{Guid.NewGuid():N}"
            };
            db.ParkingPasses.Add(pass);
            await db.SaveChangesAsync();
            passId = pass.Id;
        }

        using var client = CreateAdminClient();
        var response = await client.GetAsync("/api/v1/admin/parking-passes?status=ACTIVE&lotId=1&page=1&pageSize=10");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var result = body.RootElement.GetProperty("data");
        Assert.Equal(1, result.GetProperty("totalCount").GetInt32());
        var item = Assert.Single(result.GetProperty("items").EnumerateArray());
        Assert.Equal(passId, item.GetProperty("id").GetInt64());
        Assert.Equal("Gói kiểm thử", item.GetProperty("planName").GetString());
        Assert.Equal("ACTIVE", item.GetProperty("status").GetString());

        var suspend = await client.PostAsJsonAsync($"/api/v1/parking-passes/{passId}/suspend", new
        {
            reason = "Tạm khóa theo yêu cầu kiểm thử"
        });
        Assert.Equal(HttpStatusCode.OK, suspend.StatusCode);

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<SmartParkingDbContext>();
        var suspendedPass = await verifyDb.ParkingPasses.SingleAsync(x => x.Id == passId);
        Assert.Equal("SUSPENDED", suspendedPass.Status);
    }

    private HttpClient CreateAdminClient()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SmartParkingDbContext>();
        var admin = db.Users.Find(9001L)!;
        var token = scope.ServiceProvider.GetRequiredService<ITokenService>()
            .GenerateAccessToken(admin, Roles.Admin);
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }
}
