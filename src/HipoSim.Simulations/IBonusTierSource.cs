using HipoSim.FinancialEngine;

namespace HipoSim.Simulations;

/// <summary>
/// Where the simulation reads the Good Payer Bonus table in force. It is read on every simulation, so a change made
/// by the platform administrator (US10) applies to the next one without restarting the API.
/// </summary>
public interface IBonusTierSource
{
    Task<IReadOnlyList<GoodPayerBonusTier>> GetCurrentAsync(CancellationToken cancellationToken = default);
}

/// <summary>The reference table of the engine, for hosts that do not store parameters.</summary>
public sealed class ReferenceBonusTierSource : IBonusTierSource
{
    public Task<IReadOnlyList<GoodPayerBonusTier>> GetCurrentAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(BenefitsEngine.ReferenceTiers);
}
