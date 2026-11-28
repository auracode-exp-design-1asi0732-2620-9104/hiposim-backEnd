using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using HipoSim.Api.Auth;
using HipoSim.Api.Data;
using HipoSim.Api.Options;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace HipoSim.Api.Tests;

/// <summary>Rol Administrador de la plataforma: seed, JWT, login and 403 for the other roles.</summary>
public sealed class AdminRoleTests
{
    private const string SigningKey = "Only_for_testserver_this_signing_key_is_long_enough_2026";
    private const string AdminEmail = "admin@hiposim.test";
    private const string AdminPassword = "Admin-Password-2026";

    private static readonly JwtOptions JwtSettings = new()
    {
        Issuer = "HipoSimTests",
        Audience = "HipoSimTestClients",
        SigningKey = SigningKey,
        ExpiresInSeconds = 3600
    };

    private sealed class TestApiFactory : WebApplicationFactory<Program>
    {
        private readonly string databaseName = $"admin-test-{Guid.NewGuid()}";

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

        /// <summary>Runs the real seed with the given configuration against the test database.</summary>
        public async Task SeedAsync(Dictionary<string, string?> settings)
        {
            using var scope = Services.CreateScope();
            var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
            await DatabaseSeed.SeedDevelopmentAsync(
                scope.ServiceProvider.GetRequiredService<HipoSimDbContext>(),
                configuration,
                scope.ServiceProvider.GetRequiredService<IPasswordHasher<AppUser>>());
        }

        public async Task<AppUser> AddUserAsync(string email, string role)
        {
            using var scope = Services.CreateScope();
            var database = scope.ServiceProvider.GetRequiredService<HipoSimDbContext>();
            var user = new AppUser
            {
                Id = Guid.NewGuid(),
                FullName = "Test " + role,
                Email = email,
                EmailNormalized = email,
                Phone = "987654321",
                Role = role,
                AgencyId = role == Roles.Advisor ? DatabaseSeed.DemoAgencyId : null
            };
            database.Users.Add(user);
            await database.SaveChangesAsync();
            return user;
        }
    }

    private static Dictionary<string, string?> AdminSeed(string? password = AdminPassword) => new()
    {
        ["Seed:Admin:Email"] = AdminEmail,
        ["Seed:Admin:Password"] = password
    };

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

    [Fact]
    public async Task Seed_creates_the_admin_once_and_the_admin_signs_in_with_the_admin_role()
    {
        using var factory = new TestApiFactory();
        await factory.SeedAsync(AdminSeed());
        await factory.SeedAsync(AdminSeed());

        using (var scope = factory.Services.CreateScope())
        {
            var admins = await scope.ServiceProvider.GetRequiredService<HipoSimDbContext>().Users
                .Where(u => u.Role == Roles.Admin).ToListAsync();
            var admin = Assert.Single(admins);
            Assert.Equal(AdminEmail, admin.Email);
            Assert.Null(admin.AgencyId);
            Assert.NotEqual(AdminPassword, admin.PasswordHash);
        }

        using var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/login", new { email = AdminEmail, password = AdminPassword });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("admin", json.RootElement.GetProperty("user").GetProperty("role").GetString());
        var token = new JwtSecurityTokenHandler().ReadJwtToken(json.RootElement.GetProperty("accessToken").GetString());
        Assert.Contains(token.Claims, c => c.Type == ClaimTypes.Role && c.Value == "admin");
        Assert.DoesNotContain(token.Claims, c => c.Type == "agencyId");
    }

    [Fact]
    public async Task Seed_without_password_creates_no_admin()
    {
        using var factory = new TestApiFactory();
        await factory.SeedAsync(AdminSeed(password: null));

        using var scope = factory.Services.CreateScope();
        Assert.False(await scope.ServiceProvider.GetRequiredService<HipoSimDbContext>().Users
            .AnyAsync(u => u.Role == Roles.Admin));
    }

    [Fact]
    public async Task Seed_rejects_a_short_admin_password()
    {
        using var factory = new TestApiFactory();

        await Assert.ThrowsAsync<InvalidOperationException>(() => factory.SeedAsync(AdminSeed(password: "short")));
    }

    [Fact]
    public async Task Admin_gets_its_own_profile()
    {
        using var factory = new TestApiFactory();
        var admin = await factory.AddUserAsync(AdminEmail, Roles.Admin);
        using var client = ClientFor(factory, admin);

        var response = await client.GetAsync("/api/admin/me");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(admin.Id, json.RootElement.GetProperty("id").GetGuid());
        Assert.Equal("admin", json.RootElement.GetProperty("role").GetString());
    }

    [Theory]
    [InlineData("buyer")]
    [InlineData("advisor")]
    public async Task Buyers_and_advisors_get_403_on_admin_routes(string role)
    {
        using var factory = new TestApiFactory();
        var user = await factory.AddUserAsync($"{role}@example.com", role);
        using var client = ClientFor(factory, user);

        var response = await client.GetAsync("/api/admin/me");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Admin_routes_without_a_token_get_401()
    {
        using var factory = new TestApiFactory();
        using var client = ClientFor(factory, user: null);

        var response = await client.GetAsync("/api/admin/me");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Public_registration_never_creates_an_admin()
    {
        using var factory = new TestApiFactory();
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/auth/register", new
        {
            fullName = "Intento Admin",
            email = "intento@example.com",
            phone = "987654321",
            password = "Secure-Password-2026",
            acceptedTerms = true,
            acceptedDataProcessing = true,
            role = "admin"
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("buyer", json.RootElement.GetProperty("user").GetProperty("role").GetString());
    }

    [Fact]
    public void The_admin_role_is_allowed_by_the_database_constraint()
    {
        var options = new DbContextOptionsBuilder<HipoSimDbContext>()
            .UseNpgsql("Host=localhost;Database=model_only")
            .Options;
        using var database = new HipoSimDbContext(options);
        var model = database.GetService<Microsoft.EntityFrameworkCore.Metadata.IDesignTimeModel>().Model;
        var constraint = model.FindEntityType(typeof(AppUser))!.GetCheckConstraints()
            .Single(c => c.Name == "ck_users_role");

        Assert.Equal("role IN ('buyer', 'advisor', 'admin')", constraint.Sql);
        Assert.All(Roles.All, role => Assert.Contains($"'{role}'", constraint.Sql));
    }
}
