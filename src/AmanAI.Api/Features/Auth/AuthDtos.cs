namespace AmanAI.Api.Features.Auth;

public record RegisterRequest(string FullName, string Email, string Password, string? Phone);

/// <summary>
/// Registration no longer hands out tokens: the account has to confirm its email address
/// first, and no role is granted automatically.
/// </summary>
public record RegisterResponse(Guid UserId, string Email, bool EmailConfirmationRequired);

public record ConfirmEmailRequest(Guid UserId, string Token);

public record LoginRequest(string Email, string Password);

public record RefreshRequest(string RefreshToken);

public record LogoutRequest(string RefreshToken);

public record RegisterPushTokenRequest(string Token, string Platform = "web");

public record UserDto(Guid Id, string FullName, string Email, string? Phone, IReadOnlyList<string> Roles);

public record AuthResponse(
    string AccessToken,
    string RefreshToken,
    DateTimeOffset AccessTokenExpiresAt,
    UserDto User);
