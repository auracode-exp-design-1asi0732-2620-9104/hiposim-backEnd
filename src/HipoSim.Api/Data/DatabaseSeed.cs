using HipoSim.Api.Auth;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace HipoSim.Api.Data;

/// <summary>
/// Idempotent demo seed: a demo agency, an optional advisor account and an optional platform administrator. It runs
/// in Development, and in a demo deployment only when Seed:Enabled is set.
/// </summary>
public static class DatabaseSeed
{
    public static readonly Guid DemoAgencyId = Guid.Parse("a3e32c74-3e12-43e2-b609-3189294ff3e5");

    public static async Task SeedDevelopmentAsync(
        HipoSimDbContext database,
        IConfiguration configuration,
        IPasswordHasher<AppUser> passwordHasher,
        CancellationToken cancellationToken = default)
    {
        if (!await database.Agencies.AnyAsync(a => a.Id == DemoAgencyId, cancellationToken))
        {
            database.Agencies.Add(new Agency
            {
                Id = DemoAgencyId,
                Name = "HipoSim Demo Agency",
                CreatedAt = DateTimeOffset.UtcNow
            });
            await database.SaveChangesAsync(cancellationToken);
        }

        await SeedAccountAsync(database, configuration, passwordHasher, "Seed:Advisor",
            "Demo Advisor", Roles.Advisor, DemoAgencyId, cancellationToken);
        await SeedAccountAsync(database, configuration, passwordHasher, "Seed:Admin",
            "HipoSim Admin", Roles.Admin, agencyId: null, cancellationToken);
    }

    /// <summary>
    /// Creates the account configured under <paramref name="section"/> (Email and Password) if it does not exist.
    /// Without both values nothing is created: an account never gets a hard-coded password.
    /// </summary>
    private static async Task SeedAccountAsync(
        HipoSimDbContext database,
        IConfiguration configuration,
        IPasswordHasher<AppUser> passwordHasher,
        string section,
        string fullName,
        string role,
        Guid? agencyId,
        CancellationToken cancellationToken)
    {
        var email = configuration[$"{section}:Email"]?.Trim();
        var password = configuration[$"{section}:Password"];
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
            return;
        if (password.Length < 8)
            throw new InvalidOperationException($"{section}:Password must be at least 8 characters.");
        var normalized = AccountValidation.NormalizeEmail(email);
        if (await database.Users.AnyAsync(u => u.EmailNormalized == normalized, cancellationToken))
            return;

        var now = DateTimeOffset.UtcNow;
        var user = new AppUser
        {
            Id = Guid.NewGuid(),
            FullName = fullName,
            Email = email,
            EmailNormalized = normalized,
            Phone = "000000000",
            Role = role,
            AgencyId = agencyId,
            AcceptedTermsAt = now,
            AcceptedDataProcessingAt = now,
            CreatedAt = now
        };
        user.PasswordHash = passwordHasher.HashPassword(user, password);
        database.Users.Add(user);
        await database.SaveChangesAsync(cancellationToken);
    }
}
