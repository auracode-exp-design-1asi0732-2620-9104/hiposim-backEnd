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

/// <summary>US11: the administrator previews a change of the parameters before publishing it.</summary>
public sealed class ParameterPreviewTests
{
    private const string SigningKey = "Only_for_testserver_this_signing_key_is_long_enough_2026";
    private const string PreviewUrl = "/api/admin/parameters/preview";

    // The values the migration stores.
    private const double StoredRate = 0.0885;
    private const string StoredRanges =
        """[{"minPrice":0,"maxPrice":200000,"bonus":26400},{"minPrice":200000,"maxPrice":300000,"bonus":18200},{"minPrice":300000,"maxPrice":400000,"bonus":10000}]""";

    // 264000 instead of 26400: more than the 238000 the down payment leaves.
    private const string MistypedRanges = """[{"minPrice":0,"maxPrice":400000,"bonus":264000}]""";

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
        private readonly string databaseName = $"parameter-preview-test-{Guid.NewGuid()}";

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
        public Task<int> StoreCurrentValuesAsync(double rate = StoredRate, string ranges = StoredRanges) =>
            WithDatabaseAsync(database =>
            {
                database.AdminParameters.AddRange(
                    new AdminParameter
                    {
                        Key = ParameterKeys.AnnualEffectiveRate,
                        Value = JsonSerializer.Serialize(rate),
                        EffectiveFrom = StoredSince
                    },
                    new AdminParameter
                    {
                        Key = ParameterKeys.GoodPayerBonusRanges, Value = ranges, EffectiveFrom = StoredSince
                    });
                return database.SaveChangesAsync();
            });

        /// <summary>Everything a preview must leave untouched: parameters, history and simulations.</summary>
        public Task<List<string>> SavedDataAsync() => WithDatabaseAsync(async database =>
        {
            var parameters = await database.AdminParameters.AsNoTracking().OrderBy(p => p.Key).ToListAsync();
            var saved = parameters.Select(p => $"{p.Key} {p.Value} {p.EffectiveFrom:O}").ToList();
            saved.Add($"history {await database.ParameterChanges.CountAsync()}");
            saved.Add($"simulations {await database.Simulations.CountAsync()}");
            return saved;
        });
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

    private static async Task<HttpClient> AdminClientAsync(TestApiFactory factory) =>
        ClientFor(factory, await factory.AddUserAsync(Roles.Admin));

    private static async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(expected == response.StatusCode, $"{(int)response.StatusCode}: {text}");
        using var document = JsonDocument.Parse(text);
        return document.RootElement.Clone();
    }

    private static Task<HttpResponseMessage> PostRawAsync(HttpClient client, string json) =>
        client.PostAsync(PreviewUrl, new StringContent(json, Encoding.UTF8, "application/json"));

    private static async Task<JsonElement> PreviewAsync(HttpClient client, string json) =>
        await ReadJsonAsync(await PostRawAsync(client, json));

    // The French method written out again, so the expected installments do not come from the code under test.
    private static double Installment(double financed, double annualEffectiveRate, int months = 240)
    {
        var monthly = Math.Pow(1 + annualEffectiveRate, 1.0 / 12) - 1;
        return Math.Round(financed * monthly / (1 - Math.Pow(1 + monthly, -months)), 2);
    }

    private static void AssertSide(JsonElement side, double rate, double bonus, double financed)
    {
        Assert.Equal(rate, side.GetProperty("annualEffectiveRate").GetDouble());
        Assert.Equal(bonus, side.GetProperty("goodPayerBonus").GetDouble());
        Assert.Equal(financed, side.GetProperty("financedAmount").GetDouble());
        Assert.Equal(Installment(financed, rate), side.GetProperty("monthlyInstallment").GetDouble(), 2);
    }

    private static void AssertNothingToFinance(JsonElement side, double bonus)
    {
        Assert.Equal(bonus, side.GetProperty("goodPayerBonus").GetDouble());
        Assert.Equal(JsonValueKind.Null, side.GetProperty("financedAmount").ValueKind);
        Assert.Equal(JsonValueKind.Null, side.GetProperty("monthlyInstallment").ValueKind);
    }

    [Fact]
    public async Task A_new_rate_shows_the_current_and_the_new_installment_of_the_standard_simulation()
    {
        using var factory = new TestApiFactory();
        await factory.StoreCurrentValuesAsync();
        using var client = await AdminClientAsync(factory);

        var preview = await PreviewAsync(client, """{"annualEffectiveRate":0.09}""");

        var standard = preview.GetProperty("standardSimulation");
        Assert.Equal(280_000, standard.GetProperty("propertyPrice").GetDouble());
        Assert.Equal(42_000, standard.GetProperty("downPayment").GetDouble());
        Assert.Equal(240, standard.GetProperty("termInMonths").GetInt32());
        Assert.True(standard.GetProperty("applyGoodPayerBonus").GetBoolean());
        AssertSide(preview.GetProperty("current"), 0.0885, 18_200, 219_800);
        AssertSide(preview.GetProperty("proposed"), 0.09, 18_200, 219_800);
        Assert.True(
            preview.GetProperty("proposed").GetProperty("monthlyInstallment").GetDouble()
            > preview.GetProperty("current").GetProperty("monthlyInstallment").GetDouble());
    }

    [Fact]
    public async Task New_ranges_change_the_bonus_and_keep_the_rate_in_force()
    {
        using var factory = new TestApiFactory();
        await factory.StoreCurrentValuesAsync();
        using var client = await AdminClientAsync(factory);

        // Round test values, not a bonus table.
        var preview = await PreviewAsync(client,
            """{"goodPayerBonusRanges":[{"minPrice":250000,"maxPrice":300000,"bonus":5000}]}""");

        AssertSide(preview.GetProperty("current"), 0.0885, 18_200, 219_800);
        AssertSide(preview.GetProperty("proposed"), 0.0885, 5_000, 233_000);
    }

    [Fact]
    public async Task The_rate_and_the_ranges_can_be_previewed_together()
    {
        using var factory = new TestApiFactory();
        await factory.StoreCurrentValuesAsync();
        using var client = await AdminClientAsync(factory);

        var preview = await PreviewAsync(client,
            """{"annualEffectiveRate":0.1,"goodPayerBonusRanges":[{"minPrice":0,"maxPrice":300000,"bonus":1000}]}""");

        AssertSide(preview.GetProperty("current"), 0.0885, 18_200, 219_800);
        AssertSide(preview.GetProperty("proposed"), 0.1, 1_000, 237_000);
    }

    [Fact]
    public async Task A_standard_price_outside_every_proposed_range_gets_no_bonus()
    {
        using var factory = new TestApiFactory();
        await factory.StoreCurrentValuesAsync();
        using var client = await AdminClientAsync(factory);

        var preview = await PreviewAsync(client,
            """{"goodPayerBonusRanges":[{"minPrice":0,"maxPrice":250000,"bonus":5000}]}""");

        AssertSide(preview.GetProperty("proposed"), 0.0885, 0, 238_000);
    }

    [Fact]
    public async Task The_current_side_uses_the_published_values()
    {
        using var factory = new TestApiFactory();
        await factory.StoreCurrentValuesAsync(0.11, """[{"minPrice":0,"maxPrice":300000,"bonus":3000}]""");
        using var client = await AdminClientAsync(factory);

        var preview = await PreviewAsync(client, """{"annualEffectiveRate":0.12}""");

        AssertSide(preview.GetProperty("current"), 0.11, 3_000, 235_000);
        AssertSide(preview.GetProperty("proposed"), 0.12, 3_000, 235_000);
    }

    [Fact]
    public async Task Without_stored_values_the_reference_values_are_the_current_ones()
    {
        using var factory = new TestApiFactory();
        using var client = await AdminClientAsync(factory);

        var preview = await PreviewAsync(client, """{"annualEffectiveRate":0.09}""");

        AssertSide(preview.GetProperty("current"), 0.0885, 18_200, 219_800);
    }

    [Fact]
    public async Task A_preview_saves_no_parameter_history_or_simulation()
    {
        using var factory = new TestApiFactory();
        await factory.StoreCurrentValuesAsync();
        using var client = await AdminClientAsync(factory);
        var saved = await factory.SavedDataAsync();

        await PreviewAsync(client,
            """{"annualEffectiveRate":0.2,"goodPayerBonusRanges":[{"minPrice":0,"maxPrice":300000,"bonus":1000}],"supportingDocument":"RM 001"}""");
        var published = await ReadJsonAsync(await client.GetAsync("/api/parameters"));

        Assert.Equal(saved, await factory.SavedDataAsync());
        Assert.Equal(0.0885, published.GetProperty("annualEffectiveRate").GetDouble());
        Assert.Equal(3, published.GetProperty("goodPayerBonusRanges").GetArrayLength());
    }

    [Fact]
    public async Task What_the_preview_shows_is_what_the_simulation_gives_after_publishing()
    {
        const string Rate = "0.095";
        const string Table = """[{"minPrice":0,"maxPrice":300000,"bonus":12000}]""";
        using var factory = new TestApiFactory();
        await factory.StoreCurrentValuesAsync();
        using var client = await AdminClientAsync(factory);

        var preview = await PreviewAsync(client,
            $$"""{"annualEffectiveRate":{{Rate}},"goodPayerBonusRanges":{{Table}}}""");
        await ReadJsonAsync(await client.PutAsync(
            "/api/admin/parameters/annualEffectiveRate", new StringContent(
                $$"""{"annualEffectiveRate":{{Rate}},"supportingDocument":"RM 001"}""", Encoding.UTF8, "application/json")));
        await ReadJsonAsync(await client.PutAsync(
            "/api/admin/parameters/goodPayerBonusRanges", new StringContent(
                $$"""{"goodPayerBonusRanges":{{Table}},"supportingDocument":"RM 001"}""", Encoding.UTF8, "application/json")));
        var simulation = await ReadJsonAsync(await client.PostAsJsonAsync("/api/simulations", new
        {
            propertyPrice = 280000, downPayment = 42000, annualEffectiveRate = 0.095, termInMonths = 240,
            applyGoodPayerBonus = true
        }));
        var afterPublishing = await PreviewAsync(client, """{"annualEffectiveRate":0.2}""");

        var proposed = preview.GetProperty("proposed");
        foreach (var field in new[] { "financedAmount", "monthlyInstallment" })
        {
            Assert.Equal(proposed.GetProperty(field).GetDouble(), simulation.GetProperty(field).GetDouble());
            Assert.Equal(
                proposed.GetProperty(field).GetDouble(),
                afterPublishing.GetProperty("current").GetProperty(field).GetDouble());
        }
    }

    [Fact]
    public async Task A_mistyped_bonus_that_leaves_nothing_to_finance_is_shown_without_an_installment()
    {
        using var factory = new TestApiFactory();
        await factory.StoreCurrentValuesAsync();
        using var client = await AdminClientAsync(factory);

        var preview = await PreviewAsync(client, $$"""{"goodPayerBonusRanges":{{MistypedRanges}}}""");

        AssertSide(preview.GetProperty("current"), 0.0885, 18_200, 219_800);
        AssertNothingToFinance(preview.GetProperty("proposed"), 264_000);
    }

    [Fact]
    public async Task A_published_table_that_leaves_nothing_to_finance_does_not_block_previewing_the_fix()
    {
        using var factory = new TestApiFactory();
        await factory.StoreCurrentValuesAsync(ranges: MistypedRanges);
        using var client = await AdminClientAsync(factory);

        var preview = await PreviewAsync(client,
            """{"goodPayerBonusRanges":[{"minPrice":0,"maxPrice":400000,"bonus":26400}]}""");

        AssertNothingToFinance(preview.GetProperty("current"), 264_000);
        AssertSide(preview.GetProperty("proposed"), 0.0885, 26_400, 211_600);
    }

    [Theory]
    [InlineData("{}", "annualEffectiveRate,goodPayerBonusRanges")]
    [InlineData("""{"supportingDocument":"RM 001"}""", "annualEffectiveRate,goodPayerBonusRanges")]
    [InlineData("""{"annualEffectiveRate":0}""", "annualEffectiveRate")]
    [InlineData("""{"annualEffectiveRate":-0.05}""", "annualEffectiveRate")]
    [InlineData("""{"annualEffectiveRate":8.85}""", "annualEffectiveRate")]
    [InlineData("""{"goodPayerBonusRanges":[]}""", "goodPayerBonusRanges")]
    [InlineData("""{"annualEffectiveRate":0.09,"goodPayerBonusRanges":[]}""", "goodPayerBonusRanges")]
    [InlineData("""{"goodPayerBonusRanges":[null]}""", "goodPayerBonusRanges[0]")]
    [InlineData("""{"goodPayerBonusRanges":[{"minPrice":0,"maxPrice":300000,"bonus":300000}]}""", "goodPayerBonusRanges[0].bonus")]
    [InlineData("""{"goodPayerBonusRanges":[{"minPrice":0,"maxPrice":200000,"bonus":1},{"minPrice":100000,"maxPrice":300000,"bonus":1}]}""", "goodPayerBonusRanges")]
    [InlineData("""{"annualEffectiveRate":2,"goodPayerBonusRanges":[]}""", "annualEffectiveRate,goodPayerBonusRanges")]
    public async Task A_value_that_could_not_be_saved_cannot_be_previewed(string body, string fields)
    {
        using var factory = new TestApiFactory();
        await factory.StoreCurrentValuesAsync();
        using var client = await AdminClientAsync(factory);

        var problem = await ReadJsonAsync(await PostRawAsync(client, body), HttpStatusCode.BadRequest);

        Assert.Equal(
            fields.Split(','),
            problem.GetProperty("errors").EnumerateObject().Select(e => e.Name).Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("""{"annualEffectiveRate":"nine"}""")]
    [InlineData("""{"goodPayerBonusRanges":{}}""")]
    public async Task A_body_that_cannot_be_read_is_a_400(string body)
    {
        using var factory = new TestApiFactory();
        await factory.StoreCurrentValuesAsync();
        using var client = await AdminClientAsync(factory);

        var response = await PostRawAsync(client, body);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData(null, HttpStatusCode.Unauthorized)]
    [InlineData("buyer", HttpStatusCode.Forbidden)]
    [InlineData("advisor", HttpStatusCode.Forbidden)]
    public async Task Only_the_administrator_can_preview(string? role, HttpStatusCode expected)
    {
        using var factory = new TestApiFactory();
        await factory.StoreCurrentValuesAsync();
        using var client = ClientFor(factory, role is null ? null : await factory.AddUserAsync(role));

        var response = await PostRawAsync(client, """{"annualEffectiveRate":0.09}""");

        Assert.Equal(expected, response.StatusCode);
    }

    [Theory]
    [InlineData(null)] // The account no longer exists.
    [InlineData("buyer")] // The account is no longer an administrator.
    public async Task An_administrator_token_of_an_account_that_is_not_an_administrator_cannot_preview(string? storedRole)
    {
        using var factory = new TestApiFactory();
        await factory.StoreCurrentValuesAsync();
        var account = storedRole is null ? NewUser(Roles.Admin) : await factory.AddUserAsync(storedRole);
        account.Role = Roles.Admin; // What the old token still says.
        using var client = ClientFor(factory, account);

        var response = await PostRawAsync(client, """{"annualEffectiveRate":0.09}""");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task The_swagger_document_describes_the_preview()
    {
        using var factory = new TestApiFactory();
        using var client = factory
            .WithWebHostBuilder(builder => builder.UseSetting("Swagger:Enabled", "true"))
            .CreateClient();

        var json = await ReadJsonAsync(await client.GetAsync("/swagger/v1/swagger.json"));

        var operation = json.GetProperty("paths").GetProperty(PreviewUrl).GetProperty("post");
        Assert.True(operation.TryGetProperty("requestBody", out _));
        foreach (var status in new[] { "200", "400", "401", "403" })
            Assert.True(operation.GetProperty("responses").TryGetProperty(status, out _), status);
    }
}
