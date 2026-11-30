using HipoSim.FinancialEngine;
using Microsoft.Extensions.Options;

namespace HipoSim.Simulations;

public interface ISimulationService
{
    /// <exception cref="SimulationValidationException">The request breaks a validation rule.</exception>
    Task<SimulationResponse> CalculateAsync(SimulationRequest request, Guid? buyerId, CancellationToken cancellationToken = default);

    /// <summary>
    /// The calculation of <see cref="CalculateAsync"/> with a given bonus table instead of the one in force. Nothing
    /// is saved, so the administrator can see the effect of a change before publishing it (US11).
    /// </summary>
    /// <exception cref="SimulationValidationException">The request breaks a validation rule.</exception>
    SimulationPreview Preview(SimulationRequest request, IReadOnlyList<GoodPayerBonusTier> bonusTiers);
}

/// <summary>Result of <see cref="ISimulationService.Preview"/>.</summary>
/// <param name="AppliedBonus">Bonus subtracted from the financed amount.</param>
/// <param name="FinancedAmount">Null when the down payment and the bonus leave nothing to finance.</param>
/// <param name="MonthlyInstallment">Capital plus interest, without insurance. Null when there is nothing to finance.</param>
public sealed record SimulationPreview(double AppliedBonus, double? FinancedAmount, double? MonthlyInstallment);

/// <summary>Validates the request, applies the bonus, runs the financial engine and persists the result.</summary>
public sealed class SimulationService(
    SimulationRequestValidator validator,
    IBonusTierSource bonusTierSource,
    FinancialEngine.FinancialEngine financialEngine,
    IOptions<SimulationDefaults> defaults,
    ISimulationRepository repository,
    TimeProvider timeProvider) : ISimulationService
{
    public async Task<SimulationResponse> CalculateAsync(
        SimulationRequest request,
        Guid? buyerId,
        CancellationToken cancellationToken = default)
    {
        var validated = Validate(request);
        var tiers = await bonusTierSource.GetCurrentAsync(cancellationToken);
        var (benefit, input) = Prepare(validated, tiers);
        if (input is null)
        {
            throw new SimulationValidationException(new Dictionary<string, string[]>
            {
                ["downPayment"] = ["The down payment and the bonus leave nothing to finance."],
            });
        }

        var assumptions = defaults.Value;
        var result = financialEngine.Simulate(input);
        var summary = result.Summary;

        var openingBalance = summary.FinancedAmount;
        var schedule = new List<AmortizationEntryResponse>(result.Schedule.Count);
        foreach (var entry in result.Schedule)
        {
            schedule.Add(new AmortizationEntryResponse(
                entry.Period,
                entry.PaymentDate,
                openingBalance,
                entry.Installment,
                entry.Interest,
                entry.Amortization,
                entry.RemainingBalance,
                entry.PropertyInsurance,
                entry.CreditLifeInsurance,
                entry.TotalPayment,
                entry.IsGracePeriod));
            openingBalance = entry.RemainingBalance;
        }

        var response = new SimulationResponse(
            SimulationId: Guid.NewGuid(),
            FinancedAmount: summary.FinancedAmount,
            MonthlyInstallment: summary.RegularInstallment,
            TotalPaid: summary.TotalPaid,
            TotalInterest: summary.TotalInterest,
            AdditionalCosts: summary.AdditionalCosts,
            Tcea: summary.Tcea,
            Irr: summary.AnnualIrr,
            Npv: summary.Npv,
            Benefit: new BenefitResponse(benefit.Name, benefit.Eligible, benefit.AppliedAmount),
            Assumptions: new AssumptionsResponse(
                assumptions.MonthlyPropertyInsurance,
                assumptions.MonthlyCreditLifeInsurance,
                assumptions.AdministrativeExpenses,
                assumptions.AnnualDiscountRate),
            AmortizationSchedule: schedule);

        await repository.AddAsync(
            new SimulationRecord(response.SimulationId, buyerId, timeProvider.GetUtcNow(), input, response),
            cancellationToken);

        return response;
    }

    public SimulationPreview Preview(SimulationRequest request, IReadOnlyList<GoodPayerBonusTier> bonusTiers)
    {
        var (benefit, input) = Prepare(Validate(request), bonusTiers);
        if (input is null)
        {
            return new SimulationPreview(benefit.AppliedAmount, FinancedAmount: null, MonthlyInstallment: null);
        }

        var summary = financialEngine.Simulate(input).Summary;
        return new SimulationPreview(benefit.AppliedAmount, summary.FinancedAmount, summary.RegularInstallment);
    }

    private ValidatedSimulation Validate(SimulationRequest request)
    {
        var validation = validator.Validate(request);
        return validation.Value ?? throw new SimulationValidationException(validation.Errors);
    }

    // What the engine receives for a request and a bonus table. It is null when nothing is left to finance.
    private (BenefitResult Benefit, LoanSimulationInput? Input) Prepare(
        ValidatedSimulation validated, IReadOnlyList<GoodPayerBonusTier> bonusTiers)
    {
        var benefit = new BenefitsEngine(bonusTiers)
            .EvaluateGoodPayerBonus(validated.PropertyPrice, validated.ApplyGoodPayerBonus);

        var toFinance = Math.Round(validated.PropertyPrice - validated.DownPayment - benefit.AppliedAmount, 2);
        if (toFinance <= 0)
        {
            return (benefit, null);
        }

        var assumptions = defaults.Value;
        return (benefit, new LoanSimulationInput(
            PropertyPrice: validated.PropertyPrice,
            DownPayment: validated.DownPayment,
            RateType: RateType.Effective,
            AnnualRate: validated.AnnualEffectiveRate,
            TermInMonths: validated.TermInMonths,
            StartDate: validated.StartDate ?? TodayInLima(),
            GraceType: validated.GraceType,
            GraceMonths: validated.GracePeriodMonths,
            BenefitAmount: benefit.AppliedAmount,
            MonthlyPropertyInsurance: assumptions.MonthlyPropertyInsurance,
            MonthlyCreditLifeInsurance: assumptions.MonthlyCreditLifeInsurance,
            AdministrativeExpenses: assumptions.AdministrativeExpenses,
            AnnualDiscountRate: assumptions.AnnualDiscountRate));
    }

    // Peru does not observe daylight saving time, so Lima is always UTC-5.
    private DateOnly TodayInLima() => DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime.AddHours(-5));
}
