using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace HipoSim.Api.Parameters;

/// <summary>Financial parameters in force (US09 and US10).</summary>
[ApiController]
[Route("api/parameters")]
public sealed class ParametersController(AdminParameterStore parameters) : ControllerBase
{
    /// <summary>Get the financial parameters in force (US09, US10)</summary>
    /// <remarks>
    /// The reference TEA and the price ranges of the Bono del Buen Pagador. It is public, so the Landing Page, the app
    /// and the web app can show the values the administrator saved. `POST /api/simulations` applies these ranges to
    /// every new simulation; the rate of a simulation is still the `annualEffectiveRate` of its request.
    /// </remarks>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <response code="200">The values in force and the date since which each one applies.</response>
    [HttpGet]
    [AllowAnonymous]
    [ProducesResponseType<ParametersResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(CancellationToken cancellationToken) =>
        Ok(await parameters.GetParametersAsync(cancellationToken));
}
