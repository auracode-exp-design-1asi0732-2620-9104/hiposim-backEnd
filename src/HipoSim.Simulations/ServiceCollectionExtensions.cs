using HipoSim.FinancialEngine;
using HipoSim.Simulations.Reports;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace HipoSim.Simulations;

public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers the simulation endpoint, service and engines. The host must still register an
    /// <see cref="ISimulationRepository"/> and, optionally, a "Simulation" configuration section and an
    /// <see cref="IBonusTierSource"/>; without one, the reference table of the engine is used.
    /// </summary>
    public static IServiceCollection AddSimulations(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddControllers().AddApplicationPart(typeof(SimulationsController).Assembly);
        services.Configure<SimulationDefaults>(configuration.GetSection(SimulationDefaults.SectionName));
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<IBonusTierSource, ReferenceBonusTierSource>();
        services.TryAddSingleton(new FinancialEngine.FinancialEngine());
        services.TryAddSingleton<SimulationRequestValidator>();
        services.TryAddScoped<ISimulationService, SimulationService>();
        services.TryAddSingleton<ISimulationReportGenerator, QuestPdfSimulationReportGenerator>();
        services.TryAddScoped<ISimulationReportService, SimulationReportService>();
        return services;
    }
}
