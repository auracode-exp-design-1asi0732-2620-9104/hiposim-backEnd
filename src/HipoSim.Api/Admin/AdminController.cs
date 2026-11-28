using System.Security.Claims;
using HipoSim.Api.Auth;
using HipoSim.Api.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HipoSim.Api.Admin;

/// <summary>
/// Administración de la plataforma. Every route under <c>/api/admin</c> requires the <c>admin</c> role:
/// without a token the API answers 401, and a buyer or an advisor gets 403.
/// </summary>
[Authorize(Roles = Roles.Admin)]
[Route("api/admin")]
public sealed class AdminController(HipoSimDbContext database) : ControllerBase
{
    /// <summary>Get the signed in administrator (Administrador de la plataforma)</summary>
    /// <remarks>
    /// Lets the administration web app confirm that the session belongs to an administrator before showing its
    /// screens. The account is created by the seed (Seed__Admin__Email and Seed__Admin__Password); there is no
    /// public registration for this role.
    /// </remarks>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <response code="200">The administrator's id, name, email and role.</response>
    /// <response code="401">Missing, invalid or expired token.</response>
    /// <response code="403">The token belongs to a buyer or an advisor.</response>
    [HttpGet("me")]
    [ProducesResponseType<UserResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> Me(CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id))
            return Unauthorized();
        var admin = await database.Users.AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == id && u.Role == Roles.Admin, cancellationToken);
        return admin is null
            ? Unauthorized()
            : Ok(new UserResponse(admin.Id, admin.FullName, admin.Email, admin.Role));
    }
}
