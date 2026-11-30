using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HipoSim.Api.Data;
using HipoSim.Api.Parameters;
using HipoSim.Simulations;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HipoSim.Api.Tests;

/// <summary>US09 and US10: the parameters in force are stored in admin_parameters, and the engine reads them.</summary>
public sealed class ParametersEndpointTests
{
    private sealed class TestApiFactory : WebApplicationFactory<Program>
    {
        private readonly string databaseName = $"parameters-test-{Guid.NewGuid()}";

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("Jwt:Issuer", "HipoSimTests");
            builder.UseSetting("Jwt:Audience", "HipoSimTestClients");
            builder.UseSetting("Jwt:SigningKey", "Only_for_testserver_this_signing_key_is_long_enough_2026");
            builder.UseSetting("Jwt:ExpiresInSeconds", "3600");
            builder.UseSetting(
                "ConnectionStrings:HipoSimDb",
                "Host=localhost;Database=unused_test_only;Username=unused;Password=unused");

            builder.ConfigureTestServices(services =>
            {
                foreach (var item in services.Where(d =>
                    d.ServiceType.IsGenericType &&
                    d.ServiceType.GetGenericTypeDefinition().Name.StartsWith(
                        "IDbContextOptionsConfiguration",
                        StringComparison.Ordinal) &&
                    d.ServiceType.GenericTypeArguments.Contains(typeof(HipoSimDbContext))).ToArray())
                {
                    services.Remove(item);
                }

                foreach (var item in services.Where(d =>
                    d.ServiceType == typeof(DbContextOptions<HipoSimDbContext>)).ToArray())
                {
                    services.Remove(item);
                }

                services.AddDbContext<HipoSimDbContext>(options => options.UseInMemoryDatabase(databaseName));
            });
        }

        /// <summary>Stores a parameter value, replacing the one in force. The InMemory database starts empty.</summary>
        public async Task StoreAsync(string key, string json, DateTimeOffset effectiveFrom)
        {
            using var scope = Services.CreateScope();
            var database = scope.ServiceProvider.GetRequiredService<HipoSimDbContext>();
            var row = await database.AdminParameters.SingleOrDefaultAsync(p => p.Key == key);
            if (row is null)
            {
                row = new AdminParameter { Key = key };
                database.AdminParameters.Add(row);
            }

            row.Value = json;
            row.EffectiveFrom = effectiveFrom;
            await database.SaveChangesAsync();
        }
    }

    // Round test values, not a bonus table.
    private static string OneRange(int bonus) => $$"""[{"minPrice":250000,"maxPrice":300000,"bonus":{{bonus}}}]""";

    private static async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.Clone();
    }

    private static async Task<JsonElement> SimulateAsync(HttpClient client, double propertyPrice) =>
        await ReadJsonAsync(await client.PostAsJsonAsync("/api/simulations", new
        {
            propertyPrice, downPayment = 42000.0, annualEffectiveRate = 0.085, termInMonths = 240,
            applyGoodPayerBonus = true, startDate = "2026-10-01"
        }));

    [Fact]
    public async Task Without_stored_rows_the_reference_values_are_returned_without_a_date()
    {
        using var factory = new TestApiFactory();
        using var client = factory.CreateClient(); // no token: the endpoint is public

        var json = await ReadJsonAsync(await client.GetAsync("/api/parameters"));

        Assert.Equal(0.0885, json.GetProperty("annualEffectiveRate").GetDouble());
        var ranges = json.GetProperty("goodPayerBonusRanges").EnumerateArray()
            .Select(r => (r.GetProperty("minPrice").GetDouble(), r.GetProperty("maxPrice").GetDouble(),
                r.GetProperty("bonus").GetDouble()))
            .ToList();
        Assert.Equal([(0, 200_000, 26_400), (200_000, 300_000, 18_200), (300_000, 400_000, 10_000)], ranges);
        var dates = json.GetProperty("effectiveFrom");
        Assert.Equal(JsonValueKind.Null, dates.GetProperty("annualEffectiveRate").ValueKind);
        Assert.Equal(JsonValueKind.Null, dates.GetProperty("goodPayerBonusRanges").ValueKind);
    }

    [Fact]
    public async Task The_stored_values_are_returned_with_the_date_since_which_they_apply()
    {
        using var factory = new TestApiFactory();
        var rateDate = new DateTimeOffset(2026, 11, 20, 15, 0, 0, TimeSpan.Zero);
        var rangeDate = new DateTimeOffset(2026, 11, 21, 15, 0, 0, TimeSpan.Zero);
        await factory.StoreAsync(ParameterKeys.AnnualEffectiveRate, "0.1", rateDate);
        await factory.StoreAsync(ParameterKeys.GoodPayerBonusRanges, OneRange(5000), rangeDate);
        using var client = factory.CreateClient();

        var json = await ReadJsonAsync(await client.GetAsync("/api/parameters"));

        Assert.Equal(0.1, json.GetProperty("annualEffectiveRate").GetDouble());
        var range = Assert.Single(json.GetProperty("goodPayerBonusRanges").EnumerateArray());
        Assert.Equal(250_000, range.GetProperty("minPrice").GetDouble());
        Assert.Equal(300_000, range.GetProperty("maxPrice").GetDouble());
        Assert.Equal(5_000, range.GetProperty("bonus").GetDouble());
        var dates = json.GetProperty("effectiveFrom");
        Assert.Equal(rateDate, dates.GetProperty("annualEffectiveRate").GetDateTimeOffset());
        Assert.Equal(rangeDate, dates.GetProperty("goodPayerBonusRanges").GetDateTimeOffset());
    }

    [Fact]
    public async Task A_new_simulation_applies_the_ranges_stored_in_admin_parameters_without_a_restart()
    {
        using var factory = new TestApiFactory();
        await factory.StoreAsync(ParameterKeys.GoodPayerBonusRanges, OneRange(5000), DateTimeOffset.UtcNow);
        using var client = factory.CreateClient();

        var first = await SimulateAsync(client, 280_000);
        await factory.StoreAsync(ParameterKeys.GoodPayerBonusRanges, OneRange(7000), DateTimeOffset.UtcNow);
        var second = await SimulateAsync(client, 280_000);
        var below = await SimulateAsync(client, 240_000);
        var above = await SimulateAsync(client, 320_000);

        Assert.Equal(5_000, first.GetProperty("benefit").GetProperty("appliedAmount").GetDouble());
        Assert.Equal(233_000, first.GetProperty("financedAmount").GetDouble());
        Assert.Equal(7_000, second.GetProperty("benefit").GetProperty("appliedAmount").GetDouble());
        Assert.Equal(231_000, second.GetProperty("financedAmount").GetDouble());
        // The stored minimum and maximum both reach the engine.
        Assert.False(below.GetProperty("benefit").GetProperty("eligible").GetBoolean());
        Assert.False(above.GetProperty("benefit").GetProperty("eligible").GetBoolean());
    }

    [Theory]
    [InlineData("""[{"minPrice":0,"maxPrice":400000}]""")]
    [InlineData("""{"minPrice":0,"maxPrice":400000,"bonus":1000}""")]
    public async Task A_stored_value_with_a_wrong_shape_is_an_error_and_never_a_bonus_of_zero(string json)
    {
        using var factory = new TestApiFactory();
        await factory.StoreAsync(ParameterKeys.GoodPayerBonusRanges, json, DateTimeOffset.UtcNow);
        using var scope = factory.Services.CreateScope();
        var source = scope.ServiceProvider.GetRequiredService<IBonusTierSource>();

        Assert.IsType<AdminParameterStore>(source);
        await Assert.ThrowsAsync<JsonException>(() => source.GetCurrentAsync());
    }

    [Fact]
    public async Task The_swagger_document_describes_the_parameters_endpoint()
    {
        using var factory = new TestApiFactory();
        using var client = factory
            .WithWebHostBuilder(builder => builder.UseSetting("Swagger:Enabled", "true"))
            .CreateClient();

        var json = await ReadJsonAsync(await client.GetAsync("/swagger/v1/swagger.json"));

        var operation = json.GetProperty("paths").GetProperty("/api/parameters").GetProperty("get");
        Assert.True(operation.GetProperty("responses").TryGetProperty("200", out _));
    }
}
