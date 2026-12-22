using System.Net.Mail;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using ToyStore.Api.Infrastructure;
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
        var email = (d.Email ?? "").Trim().ToLowerInvariant();
        var fullName = (d.FullName ?? "").Trim();
        var password = d.Password ?? "";

        if (email.Length == 0 || email.Length > 120 || !MailAddress.TryCreate(email, out _))
            return BadRequest(new { error = "Укажите корректный email (до 120 символов)" });
        if (fullName.Length < 2 || fullName.Length > 120)
            return BadRequest(new { error = "Укажите имя (от 2 до 120 символов)" });
        if (password.Length < 6 || Encoding.UTF8.GetByteCount(password) > 72)
            return BadRequest(new { error = "Пароль должен быть не короче 6 символов и не длиннее 72 байт" });

        if (await db.Users.AnyAsync(u => u.Email == email))
            return Conflict(new { error = "Пользователь с таким email уже существует" });

        var role = await db.Roles.FirstOrDefaultAsync(r => r.Name == "client");
        if (role == null)
            return StatusCode(500, new { error = "В справочнике ролей отсутствует роль client" });

        var user = new AppUser
        {
            Email = email,
            FullName = fullName,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(password),
            RoleId = role.Id
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();

        return Ok(new
        {
            id = user.Id,
            token = MakeToken(user, role.Name),
            role = role.Name,
            fullName = user.FullName,
            email = user.Email
        });
    }

    [HttpPost("login")]
    public async Task<IActionResult> Login(LoginDto d)
    {
        var email = (d.Email ?? "").Trim().ToLowerInvariant();
        var user = await db.Users.Include(u => u.Role).FirstOrDefaultAsync(u => u.Email == email);
        if (user == null || !BCrypt.Net.BCrypt.Verify(d.Password ?? "", user.PasswordHash))
            return Unauthorized(new { error = "Неверный email или пароль" });

        return Ok(new
        {
            id = user.Id,
            token = MakeToken(user, user.Role.Name),
            role = user.Role.Name,
            fullName = user.FullName,
            email = user.Email
        });
    }

    [Authorize, HttpGet("me")]
    public async Task<IActionResult> Me()
    {
        var userId = User.GetUserId();
        var user = await db.Users.Include(u => u.Role).FirstOrDefaultAsync(u => u.Id == userId);
        if (user == null)
            return Unauthorized(new { error = "Пользователь не найден" });

        return Ok(new
        {
            id = user.Id,
            email = user.Email,
            fullName = user.FullName,
            role = user.Role.Name,
            createdAt = user.CreatedAt
        });
    }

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
