using HipoSim.Simulations;

namespace HipoSim.Api.Parameters;

/// <summary>Values to try before publishing them (US11). Send one or both; nothing is saved.</summary>
/// <param name="AnnualEffectiveRate">TEA to try, with the same rules as when it is saved. Omit it to keep the one in force.</param>
/// <param name="GoodPayerBonusRanges">Whole bonus table to try, with the same rules as when it is saved. Omit it to keep the one in force.</param>
public sealed record ParameterPreviewRequest(
    double? AnnualEffectiveRate,
    IReadOnlyList<GoodPayerBonusRangeRequest?>? GoodPayerBonusRanges);

/// <summary>The fixed example every preview calculates. It has no grace period.</summary>
/// <param name="PropertyPrice">Property price in PEN.</param>
/// <param name="DownPayment">Down payment in PEN.</param>
/// <param name="TermInMonths">Loan term in months.</param>
/// <param name="ApplyGoodPayerBonus">The bonus is requested, so a change of the table shows in the installment.</param>
public sealed record StandardSimulation(
    double PropertyPrice, double DownPayment, int TermInMonths, bool ApplyGoodPayerBonus)
{
    public static StandardSimulation Reference { get; } = new(280_000, 42_000, 240, true);
}

/// <summary>The standard simulation with one set of parameters.</summary>
/// <param name="AnnualEffectiveRate">TEA used, as a fraction.</param>
/// <param name="GoodPayerBonus">Bonus the table gives to the standard property; 0 when its price is outside every range.</param>
/// <param name="FinancedAmount">Price minus down payment and bonus. Null when they leave nothing to finance.</param>
/// <param name="MonthlyInstallment">Capital plus interest, without insurance. Null when there is nothing to finance.</param>
public sealed record PreviewResult(
    double AnnualEffectiveRate, double GoodPayerBonus, double? FinancedAmount, double? MonthlyInstallment)
{
    /// <summary>Calculates the standard simulation with the engine of <c>POST /api/simulations</c>, saving nothing.</summary>
    public static PreviewResult Of(
        ISimulationService simulations, double annualEffectiveRate, IReadOnlyList<GoodPayerBonusRange> ranges)
    {
        var standard = StandardSimulation.Reference;
        var preview = simulations.Preview(
            new SimulationRequest
            {
                PropertyPrice = standard.PropertyPrice,
                DownPayment = standard.DownPayment,
                AnnualEffectiveRate = annualEffectiveRate,
                TermInMonths = standard.TermInMonths,
                ApplyGoodPayerBonus = standard.ApplyGoodPayerBonus
            },
            ranges.Select(range => range.ToTier()).ToList());

        return new PreviewResult(
            annualEffectiveRate, preview.AppliedBonus, preview.FinancedAmount, preview.MonthlyInstallment);
    }
}

/// <summary>The installment of the standard simulation now and with the values to try (US11).</summary>
/// <param name="StandardSimulation">The example that was calculated.</param>
/// <param name="Current">With the values in force.</param>
/// <param name="Proposed">With the values of the request; a value that was not sent keeps the one in force.</param>
public sealed record ParameterPreviewResponse(
    StandardSimulation StandardSimulation, PreviewResult Current, PreviewResult Proposed);
