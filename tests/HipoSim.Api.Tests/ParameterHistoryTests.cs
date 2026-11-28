using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using HipoSim.Api.Admin;
using HipoSim.Api.Auth;
using HipoSim.Api.Data;
using HipoSim.Api.Options;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HipoSim.Api.Tests;

/// <summary>US12: history of the financial parameters, read only, for the platform administrator.</summary>
public sealed class ParameterHistoryTests
{
    private const string SigningKey = "Only_for_testserver_this_signing_key_is_long_enough_2026";

    private static readonly JwtOptions JwtSettings = new()
    {
        Issuer = "HipoSimTests",
        Audience = "HipoSimTestClients",
        SigningKey = SigningKey,
        ExpiresInSeconds = 3600
    };

    private sealed class TestApiFactory : WebApplicationFactory<Program>
    {
        private readonly string databaseName = $"history-test-{Guid.NewGuid()}";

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

        public async Task<AppUser> AddUserAsync(string email, string role, string fullName = "Test user")
        {
            using var scope = Services.CreateScope();
            var database = scope.ServiceProvider.GetRequiredService<HipoSimDbContext>();
            var user = new AppUser
            {
                Id = Guid.NewGuid(),
                FullName = fullName,
                Email = email,
                EmailNormalized = email,
                Phone = "987654321",
                Role = role
            };
            database.Users.Add(user);
            await database.SaveChangesAsync();
            return user;
        }

        /// <summary>Records a change the way the update endpoints of US09 and US10 do: Record, then save.</summary>
        public async Task RecordAsync(
            string key, object? previous, object? next, Guid adminId, string document = "RM N° 001-2026-VIVIENDA")
        {
            using var scope = Services.CreateScope();
            scope.ServiceProvider.GetRequiredService<ParameterChangeLog>().Record(key, previous, next, adminId, document);
            await scope.ServiceProvider.GetRequiredService<HipoSimDbContext>().SaveChangesAsync();
        }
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

    private static async Task<JsonElement> GetJsonAsync(HttpClient client, string url)
    {
        var response = await client.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.Clone();
    }

    [Fact]
    public async Task Without_changes_the_history_is_empty()
    {
        using var factory = new TestApiFactory();
        var admin = await factory.AddUserAsync("admin@hiposim.test", Roles.Admin);
        using var client = ClientFor(factory, admin);

        var json = await GetJsonAsync(client, "/api/admin/parameters/history");

        Assert.Equal(JsonValueKind.Array, json.ValueKind);
        Assert.Equal(0, json.GetArrayLength());
    }

    [Fact]
    public async Task Changes_are_listed_newest_first_with_values_and_author()
    {
        using var factory = new TestApiFactory();
        var admin = await factory.AddUserAsync("admin@hiposim.test", Roles.Admin, "HipoSim Admin");
        await factory.RecordAsync("annualEffectiveRate", 0.0885m, 0.09m, admin.Id, "  Circular BCRP 012-2026  ");
        await Task.Delay(20);
        var ranges = new[] { new { minPrice = 68800, maxPrice = 98100, bonus = 25700 } };
        await factory.RecordAsync("goodPayerBonusRanges", null, ranges, admin.Id);
        using var client = ClientFor(factory, admin);

        var json = await GetJsonAsync(client, "/api/admin/parameters/history");

        Assert.Equal(2, json.GetArrayLength());
        var newest = json[0];
        Assert.Equal("goodPayerBonusRanges", newest.GetProperty("parameterKey").GetString());
        Assert.Equal(JsonValueKind.Null, newest.GetProperty("previousValue").ValueKind);
        Assert.Equal(25700, newest.GetProperty("newValue")[0].GetProperty("bonus").GetInt32());

        var oldest = json[1];
        Assert.Equal("annualEffectiveRate", oldest.GetProperty("parameterKey").GetString());
        Assert.Equal(0.0885m, oldest.GetProperty("previousValue").GetDecimal());
        Assert.Equal(0.09m, oldest.GetProperty("newValue").GetDecimal());
        var author = oldest.GetProperty("changedBy");
        Assert.Equal(admin.Id, author.GetProperty("id").GetGuid());
        Assert.Equal("HipoSim Admin", author.GetProperty("fullName").GetString());
        Assert.Equal("admin@hiposim.test", author.GetProperty("email").GetString());
        Assert.Equal("Circular BCRP 012-2026", oldest.GetProperty("supportingDocument").GetString());
        Assert.Equal("RM N° 001-2026-VIVIENDA", newest.GetProperty("supportingDocument").GetString());
        Assert.True(oldest.GetProperty("changedAt").GetDateTimeOffset() <= newest.GetProperty("changedAt").GetDateTimeOffset());
    }

    [Fact]
    public async Task The_history_can_be_filtered_by_parameter_and_limited()
    {
        using var factory = new TestApiFactory();
        var admin = await factory.AddUserAsync("admin@hiposim.test", Roles.Admin);
        await factory.RecordAsync("annualEffectiveRate", 0.0885m, 0.09m, admin.Id);
        await Task.Delay(20);
        await factory.RecordAsync("annualEffectiveRate", 0.09m, 0.0875m, admin.Id);
        await Task.Delay(20);
        await factory.RecordAsync("goodPayerBonusRanges", null, Array.Empty<object>(), admin.Id);
        using var client = ClientFor(factory, admin);

        var rate = await GetJsonAsync(client, "/api/admin/parameters/history?parameterKey=annualEffectiveRate");
        var latest = await GetJsonAsync(client, "/api/admin/parameters/history?limit=1");

        Assert.Equal(2, rate.GetArrayLength());
        Assert.All(rate.EnumerateArray(), c => Assert.Equal("annualEffectiveRate", c.GetProperty("parameterKey").GetString()));
        Assert.Equal(0.0875m, rate[0].GetProperty("newValue").GetDecimal());
        Assert.Equal(1, latest.GetArrayLength());
        Assert.Equal("goodPayerBonusRanges", latest[0].GetProperty("parameterKey").GetString());
    }

    [Theory]
    [InlineData("?limit=0")]
    [InlineData("?limit=201")]
    public async Task A_limit_out_of_range_is_400(string query)
    {
        using var factory = new TestApiFactory();
        var admin = await factory.AddUserAsync("admin@hiposim.test", Roles.Admin);
        using var client = ClientFor(factory, admin);

        var response = await client.GetAsync("/api/admin/parameters/history" + query);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.True(json.RootElement.GetProperty("errors").TryGetProperty("limit", out _));
    }

    [Theory]
    [InlineData("buyer")]
    [InlineData("advisor")]
    public async Task Buyers_and_advisors_get_403(string role)
    {
        using var factory = new TestApiFactory();
        var user = await factory.AddUserAsync($"{role}@example.com", role);
        using var client = ClientFor(factory, user);

        var response = await client.GetAsync("/api/admin/parameters/history");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Without_a_token_it_is_401()
    {
        using var factory = new TestApiFactory();
        using var client = ClientFor(factory, user: null);

        var response = await client.GetAsync("/api/admin/parameters/history");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Recording_does_not_save_on_its_own()
    {
        using var factory = new TestApiFactory();
        var admin = await factory.AddUserAsync("admin@hiposim.test", Roles.Admin);

        using (var scope = factory.Services.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<ParameterChangeLog>()
                .Record("annualEffectiveRate", 0.0885m, 0.09m, admin.Id, "RM N° 001-2026-VIVIENDA");
            // No SaveChangesAsync: the update endpoint decides when the change and its history are stored.
        }

        using var check = factory.Services.CreateScope();
        Assert.False(await check.ServiceProvider.GetRequiredService<HipoSimDbContext>().ParameterChanges.AnyAsync());
    }

    [Fact]
    public void An_empty_parameter_key_is_rejected()
    {
        using var factory = new TestApiFactory();
        using var scope = factory.Services.CreateScope();
        var log = scope.ServiceProvider.GetRequiredService<ParameterChangeLog>();

        Assert.Throws<ArgumentException>(() => log.Record(" ", 1, 2, Guid.NewGuid(), "RM 001"));
        Assert.Throws<ArgumentException>(() => log.Record(new string('a', 61), 1, 2, Guid.NewGuid(), "RM 001"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    [InlineData("ab")]
    public void A_change_without_a_supporting_document_is_rejected(string? document)
    {
        using var factory = new TestApiFactory();
        using var scope = factory.Services.CreateScope();
        var log = scope.ServiceProvider.GetRequiredService<ParameterChangeLog>();

        Assert.NotNull(ParameterChangeLog.ValidateSupportingDocument(document));
        Assert.Throws<ArgumentException>(() => log.Record("annualEffectiveRate", 1, 2, Guid.NewGuid(), document!));
    }

    [Fact]
    public void The_supporting_document_accepts_a_reference_or_a_link_up_to_300_characters()
    {
        Assert.Null(ParameterChangeLog.ValidateSupportingDocument("RM N° 001-2026-VIVIENDA"));
        Assert.Null(ParameterChangeLog.ValidateSupportingDocument("https://www.gob.pe/institucion/vivienda/normas-legales"));
        Assert.Null(ParameterChangeLog.ValidateSupportingDocument(new string('a', 300)));
        Assert.NotNull(ParameterChangeLog.ValidateSupportingDocument(new string('a', 301)));
    }
}
