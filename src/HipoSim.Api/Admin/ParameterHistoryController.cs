using HipoSim.Api.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace HipoSim.Api.Admin;

/// <summary>History of the financial parameters (US12). Only the platform administrator can read it.</summary>
[Authorize(Roles = Roles.Admin)]
[Route("api/admin/parameters/history")]
[Tags("Admin")]
public sealed class ParameterHistoryController(ParameterChangeLog history) : ControllerBase
{
    /// <summary>List the changes of the financial parameters (US12)</summary>
    /// <remarks>
    /// Every change saved by an administrator (the reference rate of US09 and the Bono del Buen Pagador ranges of
    /// US10) is recorded with the previous value, the new value, who saved it, when, and the document that backs it. The list is read-only and
    /// goes from the newest change to the oldest.
    /// </remarks>
    /// <param name="parameterKey">Optional: only the changes of this parameter, for example `annualEffectiveRate`.</param>
    /// <param name="limit">How many changes to return, from 1 to 200. Default 50.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <response code="200">The changes, newest first. Empty when nothing has changed yet.</response>
    /// <response code="400">`limit` is outside 1 to 200, or `parameterKey` is longer than 60 characters.</response>
    /// <response code="401">Missing, invalid or expired token.</response>
    /// <response code="403">The token belongs to a buyer or an advisor.</response>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<ParameterChangeResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> List(
        [FromQuery] string? parameterKey,
        [FromQuery] int? limit,
        CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();
        if (limit is < 1 or > ParameterChangeLog.MaxLimit)
            errors["limit"] = [$"limit must be between 1 and {ParameterChangeLog.MaxLimit}."];
        if (parameterKey is { Length: > ParameterChangeLog.MaxKeyLength })
            errors["parameterKey"] = [$"parameterKey must have at most {ParameterChangeLog.MaxKeyLength} characters."];
        if (errors.Count != 0)
        {
            var details = new ValidationProblemDetails(errors)
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "One or more validation errors occurred."
            };
            details.Extensions["traceId"] = HttpContext.TraceIdentifier;
            return ValidationProblem(details);
        }

        return Ok(await history.ListAsync(
            parameterKey?.Trim(), limit ?? ParameterChangeLog.DefaultLimit, cancellationToken));
    }
}
