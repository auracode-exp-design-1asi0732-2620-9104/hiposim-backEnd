using System.Text.Json;
using HipoSim.Api.Admin;
using HipoSim.Api.Data;
using HipoSim.FinancialEngine;
using HipoSim.Simulations;
using Microsoft.EntityFrameworkCore;

namespace HipoSim.Api.Parameters;

/// <summary>Keys of <c>admin_parameters</c>, shared with the change history (US12).</summary>
public static class ParameterKeys
{
    public const string AnnualEffectiveRate = "annualEffectiveRate";
    public const string GoodPayerBonusRanges = "goodPayerBonusRanges";
}

/// <summary>One price range of the Bono del Buen Pagador, as it is stored and returned.</summary>
/// <param name="MinPrice">Lowest property price of the range, included.</param>
/// <param name="MaxPrice">Highest property price of the range, included. A price shared by two ranges takes the lower one.</param>
/// <param name="Bonus">Bonus amount in PEN.</param>
public sealed record GoodPayerBonusRange(double MinPrice, double MaxPrice, double Bonus)
{
    /// <summary>The same range as the engine applies it.</summary>
    public GoodPayerBonusTier ToTier() => new(MaxPrice, Bonus, MinPrice);
}

/// <summary>When each value in force started to apply; null if it was never stored and the reference value is used.</summary>
public sealed record ParameterEffectiveDates(DateTimeOffset? AnnualEffectiveRate, DateTimeOffset? GoodPayerBonusRanges);

/// <summary>The financial parameters in force.</summary>
/// <param name="AnnualEffectiveRate">Reference TEA as a fraction: 0.0885 means 8.85%.</param>
/// <param name="GoodPayerBonusRanges">Price ranges of the Bono del Buen Pagador. A price outside all of them gets no bonus.</param>
/// <param name="EffectiveFrom">Date since which each value applies.</param>
public sealed record ParametersResponse(
    double AnnualEffectiveRate,
    IReadOnlyList<GoodPayerBonusRange> GoodPayerBonusRanges,
    ParameterEffectiveDates EffectiveFrom);

/// <summary>The values a parameter has while <c>admin_parameters</c> has no row for it.</summary>
public static class ReferenceParameters
{
    /// <summary>Reference TEA agreed by the team for the Landing Page, the app and the API.</summary>
    public const double AnnualEffectiveRate = 0.0885;

    public static IReadOnlyList<GoodPayerBonusRange> GoodPayerBonusRanges { get; } = BenefitsEngine.ReferenceTiers
        .Select(tier => new GoodPayerBonusRange(tier.MinPropertyPrice, tier.MaxPropertyPrice, tier.Amount))
        .ToList();
}

/// <summary>
/// Reads the parameters in force from <c>admin_parameters</c> on every call. The migration creates both rows; if one
/// is missing, the reference value is used and a warning is logged. A stored value with a wrong shape is an error:
/// it never turns into a bonus of zero.
/// </summary>
public sealed class AdminParameterStore(
    HipoSimDbContext database, ParameterChangeLog changeLog, ILogger<AdminParameterStore> logger) : IBonusTierSource
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        RespectRequiredConstructorParameters = true
    };

    public async Task<ParametersResponse> GetParametersAsync(CancellationToken cancellationToken = default)
    {
        var rows = await database.AdminParameters.AsNoTracking().ToListAsync(cancellationToken);
        var rate = Read(rows, ParameterKeys.AnnualEffectiveRate, ReferenceParameters.AnnualEffectiveRate);
        var ranges = Read(rows, ParameterKeys.GoodPayerBonusRanges, ReferenceParameters.GoodPayerBonusRanges);
        return new ParametersResponse(
            rate.Value, ranges.Value, new ParameterEffectiveDates(rate.EffectiveFrom, ranges.EffectiveFrom));
    }

    /// <summary>The bonus table the engine applies to a new simulation.</summary>
    public async Task<IReadOnlyList<GoodPayerBonusTier>> GetCurrentAsync(CancellationToken cancellationToken = default)
    {
        var rows = await database.AdminParameters.AsNoTracking()
            .Where(p => p.Key == ParameterKeys.GoodPayerBonusRanges)
            .ToListAsync(cancellationToken);
        return Read(rows, ParameterKeys.GoodPayerBonusRanges, ReferenceParameters.GoodPayerBonusRanges).Value
            .Select(range => range.ToTier())
            .ToList();
    }

    /// <summary>
    /// Replaces the value in force and records the change (US12). One <c>SaveChangesAsync</c> writes both, so neither
    /// is stored without the other. The new value applies at once. The caller validates the value and the document.
    /// </summary>
    public async Task SaveAsync<T>(
        string key, T value, Guid adminId, string supportingDocument, CancellationToken cancellationToken = default)
        where T : notnull
    {
        var row = await database.AdminParameters.SingleOrDefaultAsync(p => p.Key == key, cancellationToken);

        // The history keeps the stored text as it was, even if it had a wrong shape that this change repairs.
        JsonElement? previous = null;
        if (row is null)
        {
            row = new AdminParameter { Key = key };
            database.AdminParameters.Add(row);
        }
        else
        {
            previous = JsonSerializer.Deserialize<JsonElement>(row.Value);
        }

        var change = changeLog.Record(key, previous, value, adminId, supportingDocument);
        row.Value = JsonSerializer.Serialize(value, Json);
        row.EffectiveFrom = change.ChangedAt;
        await database.SaveChangesAsync(cancellationToken);
    }

    private (T Value, DateTimeOffset? EffectiveFrom) Read<T>(List<AdminParameter> rows, string key, T reference)
    {
        var row = rows.SingleOrDefault(p => p.Key == key);
        if (row is null)
        {
            logger.LogWarning("admin_parameters has no row for {ParameterKey}; the reference value is used.", key);
            return (reference, null);
        }

        var value = JsonSerializer.Deserialize<T>(row.Value, Json)
            ?? throw new InvalidOperationException($"The stored value of the parameter '{key}' is empty.");
        return (value, row.EffectiveFrom);
    }
}
