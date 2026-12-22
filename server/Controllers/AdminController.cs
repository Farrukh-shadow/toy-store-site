using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ToyStore.Api.Infrastructure;
using ToyStore.Api.Models;

namespace ToyStore.Api.Controllers;

[ApiController, Route("api/admin"), Authorize(Roles = "admin")]
public class AdminController(ToyStoreContext db) : ControllerBase
{
    public record RoleDto(string Name);
    public record AssignRoleDto(int? RoleId, string? Role);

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
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = $"%{search.Trim()}%";
            query = query.Where(u =>
                EF.Functions.ILike(EF.Functions.Collate(u.Email, "und-x-icu"), s) ||
                EF.Functions.ILike(EF.Functions.Collate(u.FullName, "und-x-icu"), s));
        }
        if (roleId != null)
            query = query.Where(u => u.RoleId == roleId);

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
                u.RoleId,
                Role = u.Role.Name,
                u.CreatedAt,
                OrdersCount = u.Orders.Count,
                ReviewsCount = u.Reviews.Count
            })
            .ToListAsync();

        return Ok(new { total, page, pageSize, items });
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

        user.RoleId = role.Id;
        await db.SaveChangesAsync();
        return Ok(new { user.Id, user.Email, user.FullName, RoleId = role.Id, Role = role.Name });
    }
}
