using System.Security.Claims;
using HipoSim.Api.Auth;
using HipoSim.Api.Data;
using HipoSim.Simulations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HipoSim.Api.Parameters;

/// <summary>
/// Updates of the financial parameters (US09 and US10) and their preview (US11). Only the platform administrator:
/// without a token the API answers 401, and a buyer or an advisor gets 403. Every change is saved together with its
/// history entry (US12).
/// </summary>
[ApiController]
[Authorize(Roles = Roles.Admin)]
[Route("api/admin/parameters")]
[Tags("Admin")]
public sealed class AdminParametersController(
    AdminParameterStore parameters, HipoSimDbContext database, ISimulationService simulations) : ControllerBase
{
    /// <summary>Save the reference TEA (US09)</summary>
    /// <remarks>
    /// The new rate applies at once: `effectiveFrom` is the moment it is saved, and `GET /api/parameters` returns it.
    /// A rate of zero, a negative rate or a rate above 1 is rejected and the one in force is kept. Rates are
    /// fractions: send `0.09` for 9%. `POST /api/simulations` still takes the rate from its own request.
    /// </remarks>
    /// <param name="request">The new rate and the document that backs it.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <response code="200">The parameters in force after the change.</response>
    /// <response code="400">The rate or the supporting document is not valid. Nothing changes.</response>
    /// <response code="401">Missing, invalid or expired token.</response>
    /// <response code="403">The token belongs to a buyer or an advisor.</response>
    [HttpPut(ParameterKeys.AnnualEffectiveRate)]
    [ProducesResponseType<ParametersResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public Task<IActionResult> UpdateReferenceRate(
        UpdateReferenceRateRequest request, CancellationToken cancellationToken) =>
        SaveAsync(
            ParameterKeys.AnnualEffectiveRate,
            ParameterRules.Validate(request),
            () => request.AnnualEffectiveRate!.Value,
            request.SupportingDocument,
            cancellationToken);

    /// <summary>Save the Bono del Buen Pagador ranges (US10)</summary>
    /// <remarks>
    /// Replaces the whole table, which is stored sorted by minimum price, and the next simulation already uses it.
    /// Send from 1 to 10 ranges. Both prices of a range are included; two ranges may share a boundary price (it takes
    /// the lower range) but cannot overlap. A price between two ranges, or outside all of them, gets no bonus.
    /// Saved simulations are not recalculated.
    /// </remarks>
    /// <param name="request">The new ranges and the document that backs them.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <response code="200">The parameters in force after the change.</response>
    /// <response code="400">A range or the supporting document is not valid. Nothing changes.</response>
    /// <response code="401">Missing, invalid or expired token.</response>
    /// <response code="403">The token belongs to a buyer or an advisor.</response>
    [HttpPut(ParameterKeys.GoodPayerBonusRanges)]
    [ProducesResponseType<ParametersResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public Task<IActionResult> UpdateBonusRanges(
        UpdateBonusRangesRequest request, CancellationToken cancellationToken) =>
        SaveAsync(
            ParameterKeys.GoodPayerBonusRanges,
            ParameterRules.Validate(request),
            () => ParameterRules.ToRanges(request.GoodPayerBonusRanges!),
            request.SupportingDocument,
            cancellationToken);

    /// <summary>Preview a change before publishing it (US11)</summary>
    /// <remarks>
    /// Calculates a standard simulation twice: with the values in force and with the ones in the request. The standard
    /// simulation is a property of 280000 with a down payment of 42000, 240 months, no grace period and the Bono del
    /// Buen Pagador requested. Send `annualEffectiveRate`, `goodPayerBonusRanges` or both; no supporting document is
    /// needed. Nothing is saved: no parameter, history entry or simulation. When the down payment and the bonus cover
    /// the whole price, `financedAmount` and `monthlyInstallment` are null, which usually means a mistyped amount.
    /// </remarks>
    /// <param name="request">The values to try.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <response code="200">The standard simulation with the current and the proposed values.</response>
    /// <response code="400">No value was sent, or one of them could not be saved.</response>
    /// <response code="401">Missing, invalid or expired token.</response>
    /// <response code="403">The token belongs to a buyer or an advisor.</response>
    [HttpPost("preview")]
    [ProducesResponseType<ParameterPreviewResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> Preview(ParameterPreviewRequest request, CancellationToken cancellationToken)
    {
        if (await CurrentAdminIdAsync(cancellationToken) is null)
            return Unauthorized();

        var errors = ParameterRules.Validate(request);
        if (errors.Count != 0)
            return Invalid(errors);

        var current = await parameters.GetParametersAsync(cancellationToken);
        var proposedRanges = request.GoodPayerBonusRanges is { } ranges
            ? ParameterRules.ToRanges(ranges)
            : current.GoodPayerBonusRanges;

        return Ok(new ParameterPreviewResponse(
            StandardSimulation.Reference,
            PreviewResult.Of(simulations, current.AnnualEffectiveRate, current.GoodPayerBonusRanges),
            PreviewResult.Of(
                simulations, request.AnnualEffectiveRate ?? current.AnnualEffectiveRate, proposedRanges)));
    }

    // "value" builds what is stored; it is only called when there are no errors.
    private async Task<IActionResult> SaveAsync<T>(
        string key,
        Dictionary<string, string[]> errors,
        Func<T> value,
        string? supportingDocument,
        CancellationToken cancellationToken)
        where T : notnull
    {
        // The history keeps who made the change.
        if (await CurrentAdminIdAsync(cancellationToken) is not { } adminId)
            return Unauthorized();

        if (errors.Count != 0)
            return Invalid(errors);

        await parameters.SaveAsync(key, value(), adminId, supportingDocument!, cancellationToken);
        return Ok(await parameters.GetParametersAsync(cancellationToken));
    }

    // A token outlives changes to its account, so the account must still exist and still be an administrator.
    private async Task<Guid?> CurrentAdminIdAsync(CancellationToken cancellationToken) =>
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var adminId)
        && await database.Users.AsNoTracking()
            .AnyAsync(u => u.Id == adminId && u.Role == Roles.Admin, cancellationToken)
            ? adminId
            : null;

    private ActionResult Invalid(Dictionary<string, string[]> errors)
    {
        foreach (var (field, messages) in errors)
        {
            foreach (var message in messages)
                ModelState.AddModelError(field, message);
        }

        return ValidationProblem(ModelState);
    }
}
