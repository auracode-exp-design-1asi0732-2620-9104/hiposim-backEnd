using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using HipoSim.Api.Auth;
using HipoSim.Api.Data;
using HipoSim.Api.Options;
using HipoSim.Api.Parameters;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HipoSim.Api.Tests;

/// <summary>US09 and US10: the administrator saves the reference TEA and the bonus ranges.</summary>
public sealed class ParameterUpdatesTests
{
    private const string SigningKey = "Only_for_testserver_this_signing_key_is_long_enough_2026";
    private const string RateUrl = "/api/admin/parameters/annualEffectiveRate";
    private const string RangesUrl = "/api/admin/parameters/goodPayerBonusRanges";
    private const string Document = "RM N° 001-2026-VIVIENDA";

    // Round test values, not a bonus table.
    private const string StoredRanges = """[{"minPrice":250000,"maxPrice":300000,"bonus":5000}]""";
    private static readonly DateTimeOffset StoredSince = new(2026, 11, 1, 12, 0, 0, TimeSpan.Zero);

    private static readonly JwtOptions JwtSettings = new()
    {
        Issuer = "HipoSimTests",
        Audience = "HipoSimTestClients",
        SigningKey = SigningKey,
        ExpiresInSeconds = 3600
    };

    private sealed class TestApiFactory : WebApplicationFactory<Program>
    {
        private readonly string databaseName = $"parameter-updates-test-{Guid.NewGuid()}";

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("Jwt:Issuer", JwtSettings.Issuer);
            builder.UseSetting("Jwt:Audience", JwtSettings.Audience);
            builder.UseSetting("Jwt:SigningKey", SigningKey);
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

        public async Task<T> WithDatabaseAsync<T>(Func<HipoSimDbContext, Task<T>> action)
        {
            using var scope = Services.CreateScope();
            return await action(scope.ServiceProvider.GetRequiredService<HipoSimDbContext>());
        }

        public Task<AppUser> AddUserAsync(string role) => WithDatabaseAsync(async database =>
        {
            var user = NewUser(role);
            database.Users.Add(user);
            await database.SaveChangesAsync();
            return user;
        });

        /// <summary>The InMemory database starts empty; this stores what the migration would have stored.</summary>
        public Task<int> StoreCurrentValuesAsync(string ranges = StoredRanges) => WithDatabaseAsync(database =>
        {
            database.AdminParameters.AddRange(
                new AdminParameter
                {
                    Key = ParameterKeys.AnnualEffectiveRate, Value = "0.0885", EffectiveFrom = StoredSince
                },
                new AdminParameter
                {
                    Key = ParameterKeys.GoodPayerBonusRanges, Value = ranges, EffectiveFrom = StoredSince
                });
            return database.SaveChangesAsync();
        });

        public Task<List<ParameterChange>> HistoryAsync() =>
            WithDatabaseAsync(database => database.ParameterChanges.AsNoTracking().ToListAsync());

        /// <summary>The stored rows as "key value date", to prove that a rejected request changes nothing.</summary>
        public Task<List<string>> StoredAsync() => WithDatabaseAsync(async database =>
            (await database.AdminParameters.AsNoTracking().OrderBy(p => p.Key).ToListAsync())
                .Select(p => $"{p.Key} {p.Value} {p.EffectiveFrom:O}")
                .ToList());
    }

    private static AppUser NewUser(string role)
    {
        var email = $"{role}-{Guid.NewGuid():N}@hiposim.test";
        return new AppUser
        {
            Id = Guid.NewGuid(), FullName = "Test user", Email = email, EmailNormalized = email,
            Phone = "987654321", Role = role
        };
    }

    private static HttpClient ClientFor(TestApiFactory factory, AppUser? user)
    {
        var client = factory.CreateClient();
        if (user is not null)
        {
            var token = new JwtTokenService(Microsoft.Extensions.Options.Options.Create(JwtSettings), TimeProvider.System)
                .Create(user).AccessToken;
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }
        return client;
    }

    private static async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(expected == response.StatusCode, $"{(int)response.StatusCode}: {text}");
        using var document = JsonDocument.Parse(text);
        return document.RootElement.Clone();
    }

    private static Task<HttpResponseMessage> PutRawAsync(HttpClient client, string url, string json) =>
        client.PutAsync(url, new StringContent(json, Encoding.UTF8, "application/json"));

    private static async Task<JsonElement> SimulateAsync(HttpClient client, double propertyPrice) =>
        await ReadJsonAsync(await client.PostAsJsonAsync("/api/simulations", new
        {
            propertyPrice, downPayment = 42000.0, annualEffectiveRate = 0.085, termInMonths = 240,
            applyGoodPayerBonus = true, startDate = "2026-10-01"
        }));

    private static double[][] Ranges(JsonElement list) => list.EnumerateArray()
        .Select(r => new[]
        {
            r.GetProperty("minPrice").GetDouble(), r.GetProperty("maxPrice").GetDouble(),
            r.GetProperty("bonus").GetDouble()
        })
        .ToArray();

    private static string ValueJson(string? json)
    {
        using var document = JsonDocument.Parse(json!);
        return JsonSerializer.Serialize(document.RootElement);
    }

    [Fact]
    public async Task A_valid_rate_is_saved_with_its_effective_date_and_its_history_entry()
    {
        using var factory = new TestApiFactory();
        await factory.StoreCurrentValuesAsync();
        var admin = await factory.AddUserAsync(Roles.Admin);
        using var client = ClientFor(factory, admin);
        var before = DateTimeOffset.UtcNow;

        var response = await ReadJsonAsync(await client.PutAsJsonAsync(
            RateUrl, new { annualEffectiveRate = 0.09, supportingDocument = $"  {Document}  " }));
        var current = await ReadJsonAsync(await client.GetAsync("/api/parameters"));

        var savedAt = response.GetProperty("effectiveFrom").GetProperty("annualEffectiveRate").GetDateTimeOffset();
        Assert.InRange(savedAt, before.AddSeconds(-1), DateTimeOffset.UtcNow.AddSeconds(1));
        foreach (var json in new[] { response, current })
        {
            Assert.Equal(0.09, json.GetProperty("annualEffectiveRate").GetDouble());
            Assert.Equal(savedAt, json.GetProperty("effectiveFrom").GetProperty("annualEffectiveRate").GetDateTimeOffset());
            // The other parameter keeps its value and its date.
            Assert.Equal([[250_000, 300_000, 5_000]], Ranges(json.GetProperty("goodPayerBonusRanges")));
            Assert.Equal(StoredSince, json.GetProperty("effectiveFrom").GetProperty("goodPayerBonusRanges").GetDateTimeOffset());
        }

        var change = Assert.Single(await factory.HistoryAsync());
        Assert.Equal(ParameterKeys.AnnualEffectiveRate, change.ParameterKey);
        Assert.Equal("0.0885", change.PreviousValue);
        Assert.Equal("0.09", change.NewValue);
        Assert.Equal(admin.Id, change.ChangedBy);
        Assert.Equal(savedAt, change.ChangedAt);
        Assert.Equal(Document, change.SupportingDocument);
    }

    [Fact]
    public async Task A_rate_of_one_is_the_highest_accepted_and_a_missing_row_is_created()
    {
        using var factory = new TestApiFactory();
        using var client = ClientFor(factory, await factory.AddUserAsync(Roles.Admin));

        var response = await ReadJsonAsync(await client.PutAsJsonAsync(
            RateUrl, new { annualEffectiveRate = 1.0, supportingDocument = Document }));

        Assert.Equal(1.0, response.GetProperty("annualEffectiveRate").GetDouble());
        Assert.Single(await factory.StoredAsync());
        Assert.Null(Assert.Single(await factory.HistoryAsync()).PreviousValue);
    }

    [Theory]
    [InlineData("""{"annualEffectiveRate":0,"supportingDocument":"RM 001"}""", "annualEffectiveRate")]
    [InlineData("""{"annualEffectiveRate":-0.05,"supportingDocument":"RM 001"}""", "annualEffectiveRate")]
    [InlineData("""{"annualEffectiveRate":8.85,"supportingDocument":"RM 001"}""", "annualEffectiveRate")]
    [InlineData("""{"annualEffectiveRate":1.0001,"supportingDocument":"RM 001"}""", "annualEffectiveRate")]
    [InlineData("""{"supportingDocument":"RM 001"}""", "annualEffectiveRate")]
    [InlineData("""{"annualEffectiveRate":0.09}""", "supportingDocument")]
    [InlineData("""{"annualEffectiveRate":0.09,"supportingDocument":"ab"}""", "supportingDocument")]
    [InlineData("""{"annualEffectiveRate":0.09,"supportingDocument":"     "}""", "supportingDocument")]
    public async Task An_invalid_rate_update_is_rejected_and_the_current_rate_is_kept(string body, string field)
    {
        using var factory = new TestApiFactory();
        await factory.StoreCurrentValuesAsync();
        using var client = ClientFor(factory, await factory.AddUserAsync(Roles.Admin));
        var stored = await factory.StoredAsync();

        var problem = await ReadJsonAsync(await PutRawAsync(client, RateUrl, body), HttpStatusCode.BadRequest);

        Assert.Equal([field], problem.GetProperty("errors").EnumerateObject().Select(e => e.Name));
        Assert.Equal(stored, await factory.StoredAsync());
        Assert.Empty(await factory.HistoryAsync());
    }

    [Fact]
    public async Task A_supporting_document_longer_than_300_characters_is_rejected()
    {
        using var factory = new TestApiFactory();
        await factory.StoreCurrentValuesAsync();
        using var client = ClientFor(factory, await factory.AddUserAsync(Roles.Admin));

        var tooLong = await client.PutAsJsonAsync(
            RateUrl, new { annualEffectiveRate = 0.09, supportingDocument = new string('a', 301) });
        var longest = await client.PutAsJsonAsync(
            RateUrl, new { annualEffectiveRate = 0.09, supportingDocument = new string('a', 300) });

        await ReadJsonAsync(tooLong, HttpStatusCode.BadRequest);
        await ReadJsonAsync(longest);
        Assert.Single(await factory.HistoryAsync());
    }

    [Fact]
    public async Task New_ranges_are_saved_sorted_with_history_and_the_next_simulation_uses_them()
    {
        using var factory = new TestApiFactory();
        await factory.StoreCurrentValuesAsync();
        var admin = await factory.AddUserAsync(Roles.Admin);
        using var client = ClientFor(factory, admin);
        var old = await SimulateAsync(client, 280_000);

        // Sent out of order; the first two share a boundary price and there is a gap before the third.
        var response = await ReadJsonAsync(await client.PutAsJsonAsync(RangesUrl, new
        {
            goodPayerBonusRanges = new[]
            {
                new { minPrice = 280_000, maxPrice = 300_000, bonus = 7_000 },
                new { minPrice = 350_000, maxPrice = 360_000, bonus = 3_000 },
                new { minPrice = 250_000, maxPrice = 280_000, bonus = 9_000 }
            },
            supportingDocument = Document
        }));

        double[][] expected = [[250_000, 280_000, 9_000], [280_000, 300_000, 7_000], [350_000, 360_000, 3_000]];
        Assert.Equal(expected, Ranges(response.GetProperty("goodPayerBonusRanges")));
        Assert.Equal(0.0885, response.GetProperty("annualEffectiveRate").GetDouble());
        Assert.Equal(StoredSince, response.GetProperty("effectiveFrom").GetProperty("annualEffectiveRate").GetDateTimeOffset());

        Assert.Equal(5_000, old.GetProperty("benefit").GetProperty("appliedAmount").GetDouble());
        Assert.Equal(9_000, (await SimulateAsync(client, 280_000)).GetProperty("benefit").GetProperty("appliedAmount").GetDouble());
        Assert.Equal(7_000, (await SimulateAsync(client, 290_000)).GetProperty("benefit").GetProperty("appliedAmount").GetDouble());
        Assert.False((await SimulateAsync(client, 320_000)).GetProperty("benefit").GetProperty("eligible").GetBoolean());

        var change = Assert.Single(await factory.HistoryAsync());
        Assert.Equal(ParameterKeys.GoodPayerBonusRanges, change.ParameterKey);
        Assert.Equal(ValueJson(StoredRanges), ValueJson(change.PreviousValue));
        using var newValue = JsonDocument.Parse(change.NewValue);
        Assert.Equal(expected, Ranges(newValue.RootElement));
        Assert.Equal(admin.Id, change.ChangedBy);
        Assert.Equal(Document, change.SupportingDocument);
        Assert.Equal(
            change.ChangedAt,
            response.GetProperty("effectiveFrom").GetProperty("goodPayerBonusRanges").GetDateTimeOffset());
    }

    public static TheoryData<string, string, string> InvalidRanges() => new()
    {
        { "no list", "null", "goodPayerBonusRanges" },
        { "empty list", "[]", "goodPayerBonusRanges" },
        { "eleven ranges", "[" + string.Join(",", Enumerable.Range(0, 11).Select(i =>
            $$"""{"minPrice":{{i * 1000}},"maxPrice":{{i * 1000 + 900}},"bonus":100}""")) + "]", "goodPayerBonusRanges" },
        { "null range", "[null]", "goodPayerBonusRanges[0]" },
        { "no minimum", """[{"maxPrice":300000,"bonus":1000}]""", "goodPayerBonusRanges[0].minPrice" },
        { "negative minimum", """[{"minPrice":-1,"maxPrice":300000,"bonus":1000}]""", "goodPayerBonusRanges[0].minPrice" },
        { "no maximum", """[{"minPrice":0,"bonus":1000}]""", "goodPayerBonusRanges[0].maxPrice" },
        { "maximum equal to minimum", """[{"minPrice":300000,"maxPrice":300000,"bonus":1000}]""",
            "goodPayerBonusRanges[0].maxPrice" },
        { "maximum below minimum", """[{"minPrice":300000,"maxPrice":200000,"bonus":1000}]""",
            "goodPayerBonusRanges[0].maxPrice" },
        { "no bonus", """[{"minPrice":0,"maxPrice":300000}]""", "goodPayerBonusRanges[0].bonus" },
        { "bonus of zero", """[{"minPrice":0,"maxPrice":300000,"bonus":0}]""", "goodPayerBonusRanges[0].bonus" },
        { "bonus equal to the maximum price", """[{"minPrice":0,"maxPrice":300000,"bonus":300000}]""",
            "goodPayerBonusRanges[0].bonus" },
        { "error in the second range", """[{"minPrice":0,"maxPrice":100000,"bonus":1},{"minPrice":100000,"maxPrice":200000}]""",
            "goodPayerBonusRanges[1].bonus" },
        { "overlap", """[{"minPrice":250000,"maxPrice":300000,"bonus":1},{"minPrice":0,"maxPrice":250001,"bonus":1}]""",
            "goodPayerBonusRanges" },
        { "one range inside another", """[{"minPrice":0,"maxPrice":300000,"bonus":1},{"minPrice":100000,"maxPrice":200000,"bonus":1}]""",
            "goodPayerBonusRanges" },
        { "repeated range", """[{"minPrice":0,"maxPrice":300000,"bonus":1},{"minPrice":0,"maxPrice":300000,"bonus":2}]""",
            "goodPayerBonusRanges" },
    };

    [Theory]
    [MemberData(nameof(InvalidRanges))]
    public async Task Invalid_ranges_are_rejected_and_the_current_table_is_kept(string name, string ranges, string field)
    {
        using var factory = new TestApiFactory();
        await factory.StoreCurrentValuesAsync();
        using var client = ClientFor(factory, await factory.AddUserAsync(Roles.Admin));
        var stored = await factory.StoredAsync();
        var body = $$"""{"goodPayerBonusRanges":{{ranges}},"supportingDocument":"RM 001"}""";

        var problem = await ReadJsonAsync(await PutRawAsync(client, RangesUrl, body), HttpStatusCode.BadRequest);

        Assert.True(problem.GetProperty("errors").TryGetProperty(field, out _), $"{name}: {problem}");
        Assert.Single(problem.GetProperty("errors").EnumerateObject());
        Assert.Equal(stored, await factory.StoredAsync());
        Assert.Empty(await factory.HistoryAsync());
    }

    [Fact]
    public async Task Ten_ranges_are_accepted_and_ranges_without_a_supporting_document_are_not()
    {
        using var factory = new TestApiFactory();
        await factory.StoreCurrentValuesAsync();
        using var client = ClientFor(factory, await factory.AddUserAsync(Roles.Admin));
        var ten = Enumerable.Range(0, 10)
            .Select(i => new { minPrice = i * 1000, maxPrice = i * 1000 + 900, bonus = 100 }).ToArray();
        var stored = await factory.StoredAsync();

        var problem = await ReadJsonAsync(
            await client.PutAsJsonAsync(RangesUrl, new { goodPayerBonusRanges = ten }), HttpStatusCode.BadRequest);

        Assert.Equal(["supportingDocument"], problem.GetProperty("errors").EnumerateObject().Select(e => e.Name));
        Assert.Equal(stored, await factory.StoredAsync());
        var response = await ReadJsonAsync(await client.PutAsJsonAsync(
            RangesUrl, new { goodPayerBonusRanges = ten, supportingDocument = Document }));
        Assert.Equal(10, response.GetProperty("goodPayerBonusRanges").GetArrayLength());
    }

    [Theory]
    [InlineData(RateUrl, "not json")]
    [InlineData(RateUrl, """{"annualEffectiveRate":"nine","supportingDocument":"RM 001"}""")]
    [InlineData(RangesUrl, """{"goodPayerBonusRanges":{},"supportingDocument":"RM 001"}""")]
    [InlineData(RateUrl, "")]
    public async Task A_body_that_cannot_be_read_is_a_400_and_changes_nothing(string url, string body)
    {
        using var factory = new TestApiFactory();
        await factory.StoreCurrentValuesAsync();
        using var client = ClientFor(factory, await factory.AddUserAsync(Roles.Admin));
        var stored = await factory.StoredAsync();

        var response = await PutRawAsync(client, url, body);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(stored, await factory.StoredAsync());
        Assert.Empty(await factory.HistoryAsync());
    }

    [Theory]
    [InlineData(RateUrl, null, HttpStatusCode.Unauthorized)]
    [InlineData(RateUrl, "buyer", HttpStatusCode.Forbidden)]
    [InlineData(RateUrl, "advisor", HttpStatusCode.Forbidden)]
    [InlineData(RangesUrl, null, HttpStatusCode.Unauthorized)]
    [InlineData(RangesUrl, "buyer", HttpStatusCode.Forbidden)]
    [InlineData(RangesUrl, "advisor", HttpStatusCode.Forbidden)]
    public async Task Only_the_administrator_can_update_a_parameter(string url, string? role, HttpStatusCode expected)
    {
        using var factory = new TestApiFactory();
        await factory.StoreCurrentValuesAsync();
        using var client = ClientFor(factory, role is null ? null : await factory.AddUserAsync(role));
        var stored = await factory.StoredAsync();

        var response = await PutRawAsync(client, url, ValidBodyFor(url));

        Assert.Equal(expected, response.StatusCode);
        Assert.Equal(stored, await factory.StoredAsync());
        Assert.Empty(await factory.HistoryAsync());
    }

    [Theory]
    [InlineData(null)] // The account no longer exists.
    [InlineData("buyer")] // The account is no longer an administrator.
    public async Task An_administrator_token_of_an_account_that_is_not_an_administrator_cannot_save(string? storedRole)
    {
        using var factory = new TestApiFactory();
        await factory.StoreCurrentValuesAsync();
        var account = storedRole is null ? NewUser(Roles.Admin) : await factory.AddUserAsync(storedRole);
        account.Role = Roles.Admin; // What the old token still says.
        using var client = ClientFor(factory, account);
        var stored = await factory.StoredAsync();

        var response = await PutRawAsync(client, RateUrl, ValidBodyFor(RateUrl));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(stored, await factory.StoredAsync());
        Assert.Empty(await factory.HistoryAsync());
    }

    [Fact]
    public async Task A_stored_table_with_a_wrong_shape_can_be_repaired_and_the_history_keeps_it()
    {
        const string Broken = """[{"minPrice":0,"maxPrice":400000}]""";
        using var factory = new TestApiFactory();
        await factory.StoreCurrentValuesAsync(Broken);
        using var client = ClientFor(factory, await factory.AddUserAsync(Roles.Admin));

        var response = await ReadJsonAsync(await PutRawAsync(client, RangesUrl, ValidBodyFor(RangesUrl)));

        Assert.Equal([[0, 300_000, 1_000]], Ranges(response.GetProperty("goodPayerBonusRanges")));
        Assert.Equal(ValueJson(Broken), ValueJson(Assert.Single(await factory.HistoryAsync()).PreviousValue));
    }

    [Fact]
    public async Task The_history_endpoint_lists_the_saved_changes_newest_first()
    {
        using var factory = new TestApiFactory();
        await factory.StoreCurrentValuesAsync();
        using var client = ClientFor(factory, await factory.AddUserAsync(Roles.Admin));

        await ReadJsonAsync(await PutRawAsync(client, RateUrl, ValidBodyFor(RateUrl)));
        await Task.Delay(20);
        await ReadJsonAsync(await PutRawAsync(client, RangesUrl, ValidBodyFor(RangesUrl)));
        var history = await ReadJsonAsync(await client.GetAsync("/api/admin/parameters/history"));

        Assert.Equal(
            [ParameterKeys.GoodPayerBonusRanges, ParameterKeys.AnnualEffectiveRate],
            history.EnumerateArray().Select(c => c.GetProperty("parameterKey").GetString()));
        var rate = history[1];
        Assert.Equal(0.0885, rate.GetProperty("previousValue").GetDouble());
        Assert.Equal(0.09, rate.GetProperty("newValue").GetDouble());
        Assert.Equal("RM 001", rate.GetProperty("supportingDocument").GetString());
    }

    [Theory]
    [InlineData(RateUrl)]
    [InlineData(RangesUrl)]
    public async Task The_swagger_document_describes_each_update(string url)
    {
        using var factory = new TestApiFactory();
        using var client = factory
            .WithWebHostBuilder(builder => builder.UseSetting("Swagger:Enabled", "true"))
            .CreateClient();

        var json = await ReadJsonAsync(await client.GetAsync("/swagger/v1/swagger.json"));

        var operation = json.GetProperty("paths").GetProperty(url).GetProperty("put");
        Assert.True(operation.TryGetProperty("requestBody", out _));
        foreach (var status in new[] { "200", "400", "401", "403" })
            Assert.True(operation.GetProperty("responses").TryGetProperty(status, out _), status);
    }

    private static string ValidBodyFor(string url) => url == RateUrl
        ? """{"annualEffectiveRate":0.09,"supportingDocument":"RM 001"}"""
        : """{"goodPayerBonusRanges":[{"minPrice":0,"maxPrice":300000,"bonus":1000}],"supportingDocument":"RM 001"}""";
}
