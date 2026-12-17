using System.Net;
using AmanAI.Api.Common.Auth;
using AmanAI.Api.Common.Errors;
using AmanAI.Api.Common.Exceptions;
using AmanAI.Api.Common.Options;
using AmanAI.Api.Data;
using AmanAI.Api.Domain.Entities;
using AmanAI.Api.Domain.Enums;
using AmanAI.Api.Features.Notifications;
using FluentValidation;
using FluentValidation.Results;
using Hangfire;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace AmanAI.Api.Features.Auth;

public class AuthService
{
    private readonly UserManager<AppUser> _userManager;
    private readonly AppDbContext _db;
    private readonly JwtTokenService _jwtTokenService;
    private readonly IOptions<JwtOptions> _jwtOptions;
    private readonly IOptions<PublicSiteOptions> _publicSite;
    private readonly CurrentUser _currentUser;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IBackgroundJobClient _backgroundJobs;
    private readonly TimeProvider _time;
    private readonly ILogger<AuthService> _logger;

    public AuthService(
        UserManager<AppUser> userManager,
        AppDbContext db,
        JwtTokenService jwtTokenService,
        IOptions<JwtOptions> jwtOptions,
        IOptions<PublicSiteOptions> publicSite,
        CurrentUser currentUser,
        IHttpContextAccessor httpContextAccessor,
        IBackgroundJobClient backgroundJobs,
        TimeProvider time,
        ILogger<AuthService> logger)
    {
        _userManager = userManager;
        _db = db;
        _jwtTokenService = jwtTokenService;
        _jwtOptions = jwtOptions;
        _publicSite = publicSite;
        _currentUser = currentUser;
        _httpContextAccessor = httpContextAccessor;
        _backgroundJobs = backgroundJobs;
        _time = time;
        _logger = logger;
    }

    /// <summary>
    /// Creates an unconfirmed account with no role. Roles are granted by invitation (an
    /// admin grants them, or a patient's manager links the account), never by signing up.
    /// </summary>
    public async Task<RegisterResponse> RegisterAsync(
        RegisterRequest request,
        CancellationToken cancellationToken)
    {
        var email = request.Email.Trim().ToLowerInvariant();

        if (await _userManager.FindByEmailAsync(email) is not null)
        {
            throw new ConflictException("An account with this email already exists.");
        }

        var user = new AppUser
        {
            UserName = email,
            Email = email,
            EmailConfirmed = false,
            FullName = request.FullName.Trim(),
            PhoneNumber = request.Phone
        };

        var result = await _userManager.CreateAsync(user, request.Password);
        if (!result.Succeeded)
        {
            throw new ValidationException(result.Errors.Select(
                error => new ValidationFailure("Password", error.Description)));
        }

        await SendConfirmationEmailAsync(user, cancellationToken);

        return new RegisterResponse(user.Id, email, EmailConfirmationRequired: true);
    }

    public async Task ConfirmEmailAsync(ConfirmEmailRequest request, CancellationToken cancellationToken)
    {
        var user = await _userManager.FindByIdAsync(request.UserId.ToString())
                   ?? throw new NotFoundException("Account not found.");

        if (user.EmailConfirmed)
        {
            return;
        }

        var decodedToken = WebUtility.UrlDecode(request.Token);
        var result = await _userManager.ConfirmEmailAsync(user, decodedToken);

        if (!result.Succeeded)
        {
            throw new ValidationFailedException(
                "The confirmation link is invalid or has expired. Register again to get a new one.");
        }
    }

    public async Task<AuthResponse> LoginAsync(LoginRequest request, CancellationToken cancellationToken)
    {
        var email = request.Email.Trim().ToLowerInvariant();
        var user = await _userManager.FindByEmailAsync(email);

        if (user is null)
        {
            throw new UnauthorizedException("Invalid email or password.");
        }

        if (await _userManager.IsLockedOutAsync(user))
        {
            throw new UnauthorizedException("Account is locked. Try again later.");
        }

        if (!await _userManager.CheckPasswordAsync(user, request.Password))
        {
            await _userManager.AccessFailedAsync(user);
            throw new UnauthorizedException("Invalid email or password.");
        }

        if (!user.EmailConfirmed)
        {
            throw new UnauthorizedException(
                "Confirm your email address before signing in. Check your inbox for the confirmation link.");
        }

        await _userManager.ResetAccessFailedCountAsync(user);
        return await IssueTokensAsync(user, cancellationToken);
    }

    /// <summary>
    /// Rotation is a single conditional UPDATE. Two callers presenting the same refresh
    /// token used to both pass the read and both mint a new pair; now the loser affects
    /// zero rows and is treated as token reuse.
    /// </summary>
    public async Task<AuthResponse> RefreshAsync(RefreshRequest request, CancellationToken cancellationToken)
    {
        var hash = JwtTokenService.HashToken(request.RefreshToken);
        var now = _time.GetUtcNow();

        var stored = await _db.RefreshTokens
            .AsNoTracking()
            .FirstOrDefaultAsync(token => token.TokenHash == hash, cancellationToken);

        if (stored is null)
        {
            throw new UnauthorizedException("Invalid refresh token.");
        }

        if (stored.RevokedAt is not null)
        {
            await RevokeFamilyAsync(stored.UserId, now, cancellationToken);
            throw new UnauthorizedException("Refresh token has been revoked.");
        }

        if (stored.ExpiresAt <= now)
        {
            throw new UnauthorizedException("Refresh token has expired.");
        }

        var newRefreshToken = JwtTokenService.CreateRefreshToken();
        var newRefreshTokenHash = JwtTokenService.HashToken(newRefreshToken);

        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);

        var rotated = await _db.RefreshTokens
            .Where(token => token.TokenHash == hash && token.RevokedAt == null)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(token => token.RevokedAt, now)
                    .SetProperty(token => token.ReplacedByTokenHash, newRefreshTokenHash),
                cancellationToken);

        if (rotated == 0)
        {
            await transaction.RollbackAsync(cancellationToken);

            // Somebody else already rotated this token: the same value has been replayed.
            await RevokeFamilyAsync(stored.UserId, now, cancellationToken);
            throw new UnauthorizedException(
                "Refresh token reuse detected. All sessions have been revoked; sign in again.");
        }

        var user = await _userManager.FindByIdAsync(stored.UserId.ToString())
                   ?? throw new UnauthorizedException("User no longer exists.");

        _db.RefreshTokens.Add(new RefreshToken
        {
            UserId = user.Id,
            TokenHash = newRefreshTokenHash,
            ExpiresAt = now.AddDays(_jwtOptions.Value.RefreshTokenDays),
            CreatedAt = now,
            CreatedByIp = ClientIp,
            UserAgent = UserAgent
        });

        await _db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        var roles = await _userManager.GetRolesAsync(user);
        var (accessToken, expiresAt) = _jwtTokenService.CreateAccessToken(user, roles);

        return new AuthResponse(accessToken, newRefreshToken, expiresAt, ToDto(user, roles));
    }

    public async Task LogoutAsync(LogoutRequest request, CancellationToken cancellationToken)
    {
        var hash = JwtTokenService.HashToken(request.RefreshToken);
        var now = _time.GetUtcNow();

        await _db.RefreshTokens
            .Where(token => token.TokenHash == hash && token.RevokedAt == null)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(token => token.RevokedAt, now),
                cancellationToken);
    }

    public async Task<UserDto> MeAsync(CancellationToken cancellationToken)
    {
        var userId = _currentUser.GetRequiredUserId();
        var user = await _userManager.FindByIdAsync(userId.ToString())
                   ?? throw new UnauthorizedException("User no longer exists.");

        var roles = await _userManager.GetRolesAsync(user);
        return ToDto(user, roles);
    }

    public async Task RegisterPushTokenAsync(RegisterPushTokenRequest request, CancellationToken cancellationToken)
    {
        var userId = _currentUser.GetRequiredUserId();
        var tokenValue = request.Token.Trim();
        var now = _time.GetUtcNow();

        var existing = await _db.PushTokens
            .FirstOrDefaultAsync(token => token.Token == tokenValue, cancellationToken);

        if (existing is null)
        {
            _db.PushTokens.Add(new PushToken
            {
                UserId = userId,
                Token = tokenValue,
                Platform = request.Platform,
                IsActive = true,
                CreatedAt = now,
                LastUsedAt = now
            });
        }
        else
        {
            existing.UserId = userId;
            existing.Platform = request.Platform;
            existing.IsActive = true;
            existing.LastUsedAt = now;
        }

        await _db.SaveChangesAsync(cancellationToken);
    }

    private async Task SendConfirmationEmailAsync(AppUser user, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(user.Email))
        {
            return;
        }

        var token = await _userManager.GenerateEmailConfirmationTokenAsync(user);
        var baseUrl = _publicSite.Value.BaseUrl.TrimEnd('/');
        var link =
            $"{baseUrl}/confirm-email?userId={user.Id}&token={Uri.EscapeDataString(token)}";

        // Written to the notification outbox like every other email; the dispatcher job
        // picks it up. Never sent inline from the request.
        _db.NotificationLogs.Add(new NotificationLog
        {
            UserId = user.Id,
            Channel = NotificationChannel.Email,
            Destination = user.Email,
            Subject = "Confirm your Aman AI account",
            Body =
                $"Hello {user.FullName},{Environment.NewLine}{Environment.NewLine}" +
                $"Confirm your Aman AI account by opening this link:{Environment.NewLine}{link}" +
                $"{Environment.NewLine}{Environment.NewLine}" +
                "If you did not create this account you can ignore this message.",
            Status = NotificationStatus.Pending,
            CreatedAt = _time.GetUtcNow()
        });

        await _db.SaveChangesAsync(cancellationToken);

        _backgroundJobs.Enqueue<NotificationDispatcherJob>(
            job => job.DispatchPendingAsync(CancellationToken.None));

        _logger.LogInformation("Queued the email confirmation message for user {UserId}", user.Id);
    }

    private async Task RevokeFamilyAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await _db.RefreshTokens
            .Where(token => token.UserId == userId && token.RevokedAt == null)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(token => token.RevokedAt, now),
                cancellationToken);
    }

    private async Task<AuthResponse> IssueTokensAsync(AppUser user, CancellationToken cancellationToken)
    {
        var roles = await _userManager.GetRolesAsync(user);
        var (accessToken, expiresAt) = _jwtTokenService.CreateAccessToken(user, roles);

        var refreshToken = JwtTokenService.CreateRefreshToken();
        var now = _time.GetUtcNow();

        _db.RefreshTokens.Add(new RefreshToken
        {
            UserId = user.Id,
            TokenHash = JwtTokenService.HashToken(refreshToken),
            ExpiresAt = now.AddDays(_jwtOptions.Value.RefreshTokenDays),
            CreatedAt = now,
            CreatedByIp = ClientIp,
            UserAgent = UserAgent
        });

        await _db.SaveChangesAsync(cancellationToken);

        return new AuthResponse(accessToken, refreshToken, expiresAt, ToDto(user, roles));
    }

    private string? ClientIp =>
        _httpContextAccessor.HttpContext?.Connection.RemoteIpAddress?.ToString();

    private string? UserAgent =>
        _httpContextAccessor.HttpContext?.Request.Headers.UserAgent.ToString();

    private static UserDto ToDto(AppUser user, IEnumerable<string> roles) =>
        new(user.Id, user.FullName, user.Email ?? string.Empty, user.PhoneNumber, roles.ToList());
}
