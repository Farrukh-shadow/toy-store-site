using System.Security.Claims;

namespace ToyStore.Api.Infrastructure;

public static class UserClaimsExtensions
{
    /// <summary>Идентификатор пользователя из claim NameIdentifier (JWT).</summary>
    public static int GetUserId(this ClaimsPrincipal user)
    {
        var value = user.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!int.TryParse(value, out var id))
            throw new InvalidOperationException("В токене отсутствует идентификатор пользователя");
        return id;
    }
}
