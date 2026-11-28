namespace HipoSim.Api.Auth;

/// <summary>
/// Roles of the platform. They are stored in <c>users.role</c> and travel in the JWT role claim.
/// <list type="bullet">
/// <item><c>buyer</c>: the Comprador, created by public registration.</item>
/// <item><c>advisor</c>: the Asesor of a real estate agency, created by the seed or by the platform team.</item>
/// <item><c>admin</c>: the Administrador de la plataforma (the HipoSim team), created only by the seed.</item>
/// </list>
/// </summary>
public static class Roles
{
    public const string Buyer = "buyer";
    public const string Advisor = "advisor";
    public const string Admin = "admin";

    /// <summary>Values accepted by the <c>ck_users_role</c> check constraint.</summary>
    public static readonly IReadOnlyList<string> All = [Buyer, Advisor, Admin];
}
