using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using ToyStore.Api.Models;
using AppUser = ToyStore.Api.Models.User;

namespace ToyStore.Api.Controllers;

[ApiController, Route("api/auth")]
public class AuthController(ToyStoreContext db, IConfiguration cfg) : ControllerBase
{
    public record RegisterDto(string Email, string Password, string FullName);
    public record LoginDto(string Email, string Password);

    [HttpPost("register")]
    public async Task<IActionResult> Register(RegisterDto d)
    {
        if (string.IsNullOrWhiteSpace(d.Email) || string.IsNullOrWhiteSpace(d.FullName)
            || (d.Password?.Length ?? 0) < 6)
            return BadRequest(new { error = "Укажите email, имя и пароль (минимум 6 символов)" });

        var email = d.Email.Trim().ToLower();
        if (await db.Users.AnyAsync(u => u.Email == email))
            return Conflict(new { error = "Пользователь с таким email уже существует" });

        var role = await db.Roles.FirstAsync(r => r.Name == "client");
        var user = new AppUser
        {
            Email = email,
            FullName = d.FullName.Trim(),
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(d.Password),
            RoleId = role.Id
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return Ok(new { token = MakeToken(user, role.Name), role = role.Name, fullName = user.FullName });
    }

    [HttpPost("login")]
    public async Task<IActionResult> Login(LoginDto d)
    {
        var email = (d.Email ?? "").Trim().ToLower();
        var user = await db.Users.Include(u => u.Role).FirstOrDefaultAsync(u => u.Email == email);
        if (user == null || !BCrypt.Net.BCrypt.Verify(d.Password ?? "", user.PasswordHash))
            return Unauthorized(new { error = "Неверный email или пароль" });
        return Ok(new { token = MakeToken(user, user.Role.Name), role = user.Role.Name, fullName = user.FullName });
    }

    [Authorize, HttpGet("me")]
    public IActionResult Me() => Ok(new
    {
        id = User.FindFirstValue(ClaimTypes.NameIdentifier),
        email = User.FindFirstValue(ClaimTypes.Email),
        role = User.FindFirstValue(ClaimTypes.Role)
    });

    private string MakeToken(AppUser u, string role)
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(cfg["Jwt:Key"]!));
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Subject = new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.NameIdentifier, u.Id.ToString()),
                new Claim(ClaimTypes.Email, u.Email),
                new Claim(ClaimTypes.Role, role)
            }),
            Expires = DateTime.UtcNow.AddHours(8),
            SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256)
        });
    }
}