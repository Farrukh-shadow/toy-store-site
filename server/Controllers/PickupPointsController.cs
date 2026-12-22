using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ToyStore.Api.Models;

namespace ToyStore.Api.Controllers;

[ApiController, Route("api/pickup-points")]
public class PickupPointsController(ToyStoreContext db) : ControllerBase
{
    public record PickupPointDto(string Name, string Address, string? Phone);

    [HttpGet]
    public async Task<IActionResult> List() =>
        Ok(await db.PickupPoints.OrderBy(p => p.Name)
            .Select(p => new { p.Id, p.Name, p.Address, p.Phone })
            .ToListAsync());

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Get(int id)
    {
        var point = await db.PickupPoints
            .Where(p => p.Id == id)
            .Select(p => new { p.Id, p.Name, p.Address, p.Phone })
            .FirstOrDefaultAsync();
        return point == null ? NotFound(new { error = "Пункт выдачи не найден" }) : Ok(point);
    }

    [Authorize(Roles = "admin,manager"), HttpPost]
    public async Task<IActionResult> Create(PickupPointDto d)
    {
        var (name, address, phone, error) = Validate(d);
        if (error != null)
            return BadRequest(new { error });

        var point = new PickupPoint { Name = name!, Address = address!, Phone = phone };
        db.PickupPoints.Add(point);
        await db.SaveChangesAsync();
        return Created($"/api/pickup-points/{point.Id}", new { point.Id, point.Name, point.Address, point.Phone });
    }

    [Authorize(Roles = "admin,manager"), HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, PickupPointDto d)
    {
        var point = await db.PickupPoints.FindAsync(id);
        if (point == null)
            return NotFound(new { error = "Пункт выдачи не найден" });

        var (name, address, phone, error) = Validate(d);
        if (error != null)
            return BadRequest(new { error });

        point.Name = name!;
        point.Address = address!;
        point.Phone = phone;
        await db.SaveChangesAsync();
        return Ok(new { point.Id, point.Name, point.Address, point.Phone });
    }

    [Authorize(Roles = "admin"), HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        var point = await db.PickupPoints.FindAsync(id);
        if (point == null)
            return NotFound(new { error = "Пункт выдачи не найден" });
        if (await db.Orders.AnyAsync(o => o.PickupPointId == id))
            return Conflict(new { error = "Нельзя удалить пункт выдачи, к которому привязаны заказы" });

        db.PickupPoints.Remove(point);
        await db.SaveChangesAsync();
        return NoContent();
    }

    private static (string? Name, string? Address, string? Phone, string? Error) Validate(PickupPointDto d)
    {
        var name = (d.Name ?? "").Trim();
        var address = (d.Address ?? "").Trim();
        var phone = string.IsNullOrWhiteSpace(d.Phone) ? null : d.Phone.Trim();

        if (name.Length < 1 || name.Length > 100)
            return (null, null, null, "Название пункта выдачи должно быть от 1 до 100 символов");
        if (address.Length < 1 || address.Length > 200)
            return (null, null, null, "Адрес пункта выдачи должен быть от 1 до 200 символов");
        if (phone is { Length: > 30 })
            return (null, null, null, "Телефон не должен превышать 30 символов");

        return (name, address, phone, null);
    }
}
