using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using BCrypt.Net;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TexasApplicatorPortal.Application.Common.Interfaces;
using TexasApplicatorPortal.Contracts.Applicator;
using TexasApplicatorPortal.Infrastructure.Services.Auth;

namespace TexasApplicatorPortal.Api.Controllers;

[ApiController]
[Route("api/auth")]
public sealed class AuthController : ControllerBase
{
    private readonly IApplicatorDbContext _db;
    private readonly IJwtTokenService _jwt;

    public AuthController(IApplicatorDbContext db, IJwtTokenService jwt)
    {
        _db = db;
        _jwt = jwt;
    }

    [HttpPost("login")]
    [AllowAnonymous]
    public async Task<ActionResult<LoginResponse>> Login([FromBody] LoginRequest request, CancellationToken ct)
    {
        var email = request.Email.Trim().ToLowerInvariant();
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Email.ToLower() == email && u.IsActive, ct);
        if (user == null || !BCrypt.Net.BCrypt.Verify(request.Password, user.PasswordHash))
            return Unauthorized(new { message = "Invalid email or password." });

        var (token, expiresAt) = _jwt.CreateToken(user);
        return Ok(new LoginResponse(
            token,
            expiresAt,
            new ApplicatorUserDto(user.Id, user.Name, user.Email, user.Role)
        ));
    }

    [HttpGet("me")]
    [Authorize]
    public ActionResult<ApplicatorUserDto> Me()
    {
        var idStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
        long.TryParse(idStr, out var userId);
        return Ok(new ApplicatorUserDto(
            userId,
            User.FindFirstValue(ClaimTypes.Name) ?? "User",
            User.FindFirstValue(ClaimTypes.Email) ?? string.Empty,
            User.FindFirstValue(ClaimTypes.Role) ?? "Operator"
        ));
    }
}
