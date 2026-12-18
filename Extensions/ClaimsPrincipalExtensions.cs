using System.Security.Claims;

namespace online_shopping.Extensions;

// Id пользователя из JWT. В DRF это request.user.id.
public static class ClaimsPrincipalExtensions
{
    public static int GetUserId(this ClaimsPrincipal user)
    {
        var value = user.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!int.TryParse(value, out var userId))
        {
            throw new InvalidOperationException("The authenticated user id claim is missing or invalid.");
        }

        return userId;
    }
}
