using System.Security.Claims;
using CarService.DAL.Entities;

namespace CarService.Api.Auth;

public static class ClaimsPrincipalExtensions
{
    // Викликається лише в методах з [Authorize]: там клейм sub гарантовано є
    public static int GetUserId(this ClaimsPrincipal user) =>
        int.Parse(user.FindFirstValue(AppClaims.UserId)!);

    public static bool IsStaff(this ClaimsPrincipal user) =>
        user.IsInRole(RoleNames.Staff) || user.IsInRole(RoleNames.Admin);
}
