using System.Net.Mail;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ToyStore.Api.Infrastructure;
using ToyStore.Api.Models;

namespace ToyStore.Api.Controllers;

[ApiController, Route("api/admin"), Authorize(Roles = "admin")]
public class AdminController(ToyStoreContext db, IWebHostEnvironment env) : ControllerBase
{
    public record RoleDto(string Name);
    public record AssignRoleDto(int? RoleId, string? Role);
    public record CreateUserDto(string Email, string FullName, string Password, int RoleId);
    public record UpdateUserDto(string Email, string FullName, int RoleId, string? Address);

    private static readonly string[] SystemRoles = { "client", "manager", "admin" };

    private static bool IsSystemRole(string name) =>
        SystemRoles.Contains(name, StringComparer.OrdinalIgnoreCase);

    // ----- Роли -----

    [HttpGet("roles")]
    public async Task<IActionResult> Roles() =>
        Ok(await db.Roles.OrderBy(r => r.Id)
            .Select(r => new { r.Id, r.Name, UsersCount = r.Users.Count })
            .ToListAsync());

    [HttpPost("roles")]
    public async Task<IActionResult> CreateRole(RoleDto d)
    {
        var name = (d.Name ?? "").Trim();
        if (name.Length < 2 || name.Length > 30)
            return BadRequest(new { error = "Название роли должно быть от 2 до 30 символов" });

        var existingRoles = await db.Roles.Select(r => r.Name).ToListAsync();
        if (existingRoles.Any(r => string.Equals(r, name, StringComparison.OrdinalIgnoreCase)))
            return Conflict(new { error = "Роль с таким названием уже существует" });

        var role = new Role { Name = name };
        db.Roles.Add(role);
        await db.SaveChangesAsync();
        return Created($"/api/admin/roles/{role.Id}", new { role.Id, role.Name });
    }

    [HttpPut("roles/{id:int}")]
    public async Task<IActionResult> RenameRole(int id, RoleDto d)
    {
        var role = await db.Roles.FindAsync(id);
        if (role == null)
            return NotFound(new { error = "Роль не найдена" });
        if (IsSystemRole(role.Name))
            return BadRequest(new { error = "Системные роли client, manager и admin изменять нельзя" });

        var name = (d.Name ?? "").Trim();
        if (name.Length < 2 || name.Length > 30)
            return BadRequest(new { error = "Название роли должно быть от 2 до 30 символов" });

        var existingRoles = await db.Roles.Where(r => r.Id != id).Select(r => r.Name).ToListAsync();
        if (existingRoles.Any(r => string.Equals(r, name, StringComparison.OrdinalIgnoreCase)))
            return Conflict(new { error = "Роль с таким названием уже существует" });

        role.Name = name;
        await db.SaveChangesAsync();
        return Ok(new { role.Id, role.Name });
    }

    [HttpDelete("roles/{id:int}")]
    public async Task<IActionResult> DeleteRole(int id)
    {
        var role = await db.Roles.FindAsync(id);
        if (role == null)
            return NotFound(new { error = "Роль не найдена" });
        if (IsSystemRole(role.Name))
            return BadRequest(new { error = "Системные роли client, manager и admin удалять нельзя" });
        if (await db.Users.AnyAsync(u => u.RoleId == id))
            return Conflict(new { error = "Нельзя удалить роль, назначенную пользователям" });

        db.Roles.Remove(role);
        await db.SaveChangesAsync();
        return NoContent();
    }

    // ----- Пользователи -----

    [HttpGet("users")]
    public async Task<IActionResult> Users(string? search, int? roleId, int page = 1, int pageSize = 20)
    {
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = db.Users.AsQueryable();
        if (roleId != null)
            query = query.Where(u => u.RoleId == roleId);
        query = await UserSearch.ApplyAsync(query, search);

        var total = await query.CountAsync();
        var items = await query
            .OrderBy(u => u.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(u => new
            {
                u.Id,
                u.Email,
                u.FullName,
                u.AvatarUrl,
                u.Address,
                u.RoleId,
                Role = u.Role.Name,
                u.CreatedAt,
                OrdersCount = u.Orders.Count,
                ReviewsCount = u.Reviews.Count
            })
            .ToListAsync();

        return Ok(new { total, page, pageSize, items });
    }

    [HttpPost("users")]
    public async Task<IActionResult> CreateUser(CreateUserDto d)
    {
        var email = (d.Email ?? "").Trim().ToLowerInvariant();
        var fullName = (d.FullName ?? "").Trim();
        if (!MailAddress.TryCreate(email, out _) || email.Length > 120)
            return BadRequest(new { error = "Укажите корректный email (до 120 символов)" });
        if (fullName.Length < 2 || fullName.Length > 120)
            return BadRequest(new { error = "Имя должно быть от 2 до 120 символов" });
        if (string.IsNullOrWhiteSpace(d.Password) || d.Password.Length < 6 || Encoding.UTF8.GetByteCount(d.Password) > 72)
            return BadRequest(new { error = "Пароль должен быть не короче 6 символов и не длиннее 72 байт" });
        if (await db.Users.AnyAsync(u => u.Email == email))
            return Conflict(new { error = "Пользователь с таким email уже существует" });
        var role = await db.Roles.FindAsync(d.RoleId);
        if (role == null)
            return BadRequest(new { error = "Указанная роль не найдена" });

        var user = new User
        {
            Email = email,
            FullName = fullName,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(d.Password),
            RoleId = role.Id
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return Created($"/api/admin/users/{user.Id}", new { user.Id, user.Email, user.FullName, user.RoleId, Role = role.Name });
    }

    [HttpPut("users/{id:int}")]
    public async Task<IActionResult> UpdateUser(int id, UpdateUserDto d)
    {
        var email = (d.Email ?? "").Trim().ToLowerInvariant();
        var fullName = (d.FullName ?? "").Trim();
        var address = d.Address?.Trim();
        if (!MailAddress.TryCreate(email, out _) || email.Length > 120)
            return BadRequest(new { error = "Укажите корректный email (до 120 символов)" });
        if (fullName.Length < 2 || fullName.Length > 120)
            return BadRequest(new { error = "Имя должно быть от 2 до 120 символов" });
        if (address is { Length: > 300 })
            return BadRequest(new { error = "Адрес не должен превышать 300 символов" });
        if (await db.Users.AnyAsync(u => u.Id != id && u.Email == email))
            return Conflict(new { error = "Пользователь с таким email уже существует" });
        var user = await db.Users.FindAsync(id);
        if (user == null)
            return NotFound(new { error = "Пользователь не найден" });
        var role = await db.Roles.FindAsync(d.RoleId);
        if (role == null)
            return BadRequest(new { error = "Указанная роль не найдена" });

        if (user.Id == User.GetUserId() && role.Name != "admin")
            return BadRequest(new { error = "Нельзя понизить роль собственного аккаунта" });
        if (user.RoleId != role.Id)
        {
            var currentRole = await db.Roles.Where(r => r.Id == user.RoleId).Select(r => r.Name).FirstOrDefaultAsync();
            if (string.Equals(currentRole, "admin", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(role.Name, "admin", StringComparison.OrdinalIgnoreCase) &&
                await db.Users.CountAsync(u => u.RoleId == user.RoleId) <= 1)
                return Conflict(new { error = "Нельзя понизить последнего администратора" });
        }

        var normalizedAddress = string.IsNullOrWhiteSpace(address) ? null : address;
        if (!string.Equals(user.Address, normalizedAddress, StringComparison.Ordinal))
        {
            user.AddressLatitude = null;
            user.AddressLongitude = null;
        }
        user.Email = email;
        user.FullName = fullName;
        user.RoleId = role.Id;
        user.Address = normalizedAddress;
        await db.SaveChangesAsync();
        return Ok(new { user.Id, user.Email, user.FullName, user.RoleId, Role = role.Name, user.AvatarUrl, user.Address });
    }

    [HttpGet("users/{id:int}")]
    public async Task<IActionResult> GetUser(int id)
    {
        var user = await db.Users
            .Where(u => u.Id == id)
            .Select(u => new
            {
                u.Id,
                u.Email,
                u.FullName,
                u.AvatarUrl,
                u.Address,
                u.AddressLatitude,
                u.AddressLongitude,
                u.RoleId,
                Role = u.Role.Name,
                u.CreatedAt,
                OrdersCount = u.Orders.Count,
                ReviewsCount = u.Reviews.Count,
                FavoritesCount = u.Products.Count,
                CartItemsCount = u.CartItems.Count
            })
            .FirstOrDefaultAsync();

        return user == null ? NotFound(new { error = "Пользователь не найден" }) : Ok(user);
    }

    [HttpDelete("users/{id:int}")]
    public async Task<IActionResult> DeleteUser(int id)
    {
        if (id == User.GetUserId())
            return BadRequest(new { error = "Нельзя удалить собственный аккаунт" });

        var user = await db.Users.Include(u => u.Products).FirstOrDefaultAsync(u => u.Id == id);
        if (user == null)
            return NotFound(new { error = "Пользователь не найден" });

        var roleName = await db.Roles.Where(r => r.Id == user.RoleId).Select(r => r.Name).FirstOrDefaultAsync();
        if (string.Equals(roleName, "admin", StringComparison.OrdinalIgnoreCase) &&
            await db.Users.CountAsync(u => u.RoleId == user.RoleId) <= 1)
            return Conflict(new { error = "Нельзя удалить последнего администратора" });

        var orders = await db.Orders.Include(o => o.OrderItems).Include(o => o.Status)
            .Where(o => o.UserId == id).ToListAsync();
        var reviews = await db.Reviews.Where(r => r.UserId == id).ToListAsync();
        var cartItems = await db.CartItems.Where(c => c.UserId == id).ToListAsync();
        var avatarUrl = user.AvatarUrl;

        await using var tx = await db.Database.BeginTransactionAsync();
        foreach (var order in orders)
        {
            if (!OrderStatusNames.IsCancelled(order.Status.Name) && !OrderStatusNames.IsDelivered(order.Status.Name))
                await StockOperations.ReleaseReservedAsync(db, order.OrderItems);
        }
        db.Orders.RemoveRange(orders);
        db.Reviews.RemoveRange(reviews);
        db.CartItems.RemoveRange(cartItems);
        user.Products.Clear();
        db.Users.Remove(user);
        await db.SaveChangesAsync();
        await tx.CommitAsync();

        if (!string.IsNullOrWhiteSpace(avatarUrl) && avatarUrl.StartsWith("/uploads/avatars/", StringComparison.Ordinal))
        {
            var webRoot = env.WebRootPath ?? Path.Combine(env.ContentRootPath, "wwwroot");
            var filePath = Path.Combine(webRoot, "uploads", "avatars", Path.GetFileName(avatarUrl));
            try { if (System.IO.File.Exists(filePath)) System.IO.File.Delete(filePath); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        return NoContent();
    }

    [HttpPut("users/{id:int}/role")]
    public async Task<IActionResult> AssignRole(int id, AssignRoleDto d)
    {
        if (id == User.GetUserId())
            return BadRequest(new { error = "Нельзя изменить роль собственного аккаунта" });

        var user = await db.Users.FindAsync(id);
        if (user == null)
            return NotFound(new { error = "Пользователь не найден" });

        Role? role = null;
        if (d.RoleId is int roleId)
        {
            role = await db.Roles.FindAsync(roleId);
        }
        else if (!string.IsNullOrWhiteSpace(d.Role))
        {
            var name = d.Role.Trim();
            role = (await db.Roles.ToListAsync())
                .FirstOrDefault(r => string.Equals(r.Name, name, StringComparison.OrdinalIgnoreCase));
        }

        if (role == null)
            return BadRequest(new { error = "Укажите существующую роль (roleId или role)" });

        if (user.RoleId != role.Id)
        {
            var currentRoleName = await db.Roles.Where(r => r.Id == user.RoleId).Select(r => r.Name).FirstOrDefaultAsync();
            if (string.Equals(currentRoleName, "admin", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(role.Name, "admin", StringComparison.OrdinalIgnoreCase) &&
                await db.Users.CountAsync(u => u.RoleId == user.RoleId) <= 1)
                return Conflict(new { error = "Нельзя понизить последнего администратора" });
        }

        user.RoleId = role.Id;
        await db.SaveChangesAsync();
        return Ok(new { user.Id, user.Email, user.FullName, RoleId = role.Id, Role = role.Name });
    }
}
