using System.Security.Claims;
using AmanAI.Api.Common.Exceptions;

namespace AmanAI.Api.Common.Auth;

public class CurrentUser
{
    private readonly IHttpContextAccessor _httpContextAccessor;

    public CurrentUser(IHttpContextAccessor httpContextAccessor)
    {
        _httpContextAccessor = httpContextAccessor;
    }

    public Guid? Id
    {
        get
        {
            var value = _httpContextAccessor.HttpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier);
            return Guid.TryParse(value, out var id) ? id : null;
        }
    }

    public string? Email =>
        _httpContextAccessor.HttpContext?.User.FindFirstValue(ClaimTypes.Email);

    public string? FullName =>
        _httpContextAccessor.HttpContext?.User.FindFirstValue("full_name");

    public bool IsAdmin =>
        _httpContextAccessor.HttpContext?.User.IsInRole("Admin") ?? false;

    public Guid GetRequiredUserId() =>
        Id ?? throw new UnauthorizedException("Authentication is required.");
}
