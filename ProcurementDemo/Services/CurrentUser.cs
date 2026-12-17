using System.Security.Claims;

namespace ProcurementDemo.Services;

/// <summary>Reads who is calling from the JWT (issued by FlowPilot's login).</summary>
public static class CurrentUser
{
    public static string Id(ClaimsPrincipal user)
    {
        return user.FindFirst("sub")?.Value ?? "";
    }

    public static string Name(ClaimsPrincipal user)
    {
        return user.FindFirst("name")?.Value ?? Id(user);
    }
}
