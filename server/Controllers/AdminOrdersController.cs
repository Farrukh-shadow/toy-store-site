using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ToyStore.Api.Infrastructure;
using ToyStore.Api.Models;

namespace ToyStore.Api.Controllers;

// Управление заказами администратором: создать заказ для пользователя, сменить пункт выдачи, удалить.
// Просмотр заказов: GET /api/orders (для manager и admin), смена статуса: PUT /api/orders/{id}/status (admin).
[ApiController, Route("api/admin/orders"), Authorize(Roles = "admin")]
public class AdminOrdersController(ToyStoreContext db) : ControllerBase
{
    public record OrderLineDto(int ProductId, int Quantity);
    public record CreateOrderForUserDto(int UserId, int PickupPointId, List<OrderLineDto>? Items);
    public record UpdateOrderDto(int PickupPointId);

    // Создаёт заказ от имени пользователя (резервирует товар на складах). Ответ: { "id": ... }
    [HttpPost]
    public async Task<IActionResult> Create(CreateOrderForUserDto d)
    {
        if (d.Items == null || d.Items.Count == 0)
            return BadRequest(new { error = "Добавьте в заказ хотя бы один товар" });
        if (d.Items.Any(i => i.Quantity < 1 || i.Quantity > 9999))
            return BadRequest(new { error = "Количество должно быть от 1 до 9999" });
        var ids = d.Items.Select(i => i.ProductId).ToList();
        if (ids.Distinct().Count() != ids.Count)
            return BadRequest(new { error = "Один товар указан несколько раз" });
        if (!await db.Users.AnyAsync(u => u.Id == d.UserId))
            return BadRequest(new { error = "Пользователь не найден" });
        if (!await db.PickupPoints.AnyAsync(p => p.Id == d.PickupPointId))
            return BadRequest(new { error = "Пункт выдачи не найден" });

        var products = await db.Products.Include(p => p.Stocks).Where(p => ids.Contains(p.Id)).ToListAsync();
        if (products.Count != ids.Count)
            return BadRequest(new { error = "Один из товаров не найден" });

        foreach (var line in d.Items)
        {
            var p = products.First(x => x.Id == line.ProductId);
            var available = p.Stocks.Sum(s => s.Quantity - s.Reserved);
            if (line.Quantity > available)
                return Conflict(new { error = $"Недостаточно товара «{p.Name}» (доступно {available})" });
        }

        var statuses = await db.OrderStatuses.ToListAsync();
        var status = statuses.FirstOrDefault(s => OrderStatusNames.IsNew(s.Name))
                     ?? statuses.OrderBy(s => s.Id).FirstOrDefault();
        if (status == null)
            return StatusCode(500, new { error = "Справочник статусов заказов пуст" });

        await using var tx = await db.Database.BeginTransactionAsync();
        var order = new Order
        {
            UserId = d.UserId,
            PickupPointId = d.PickupPointId,
            StatusId = status.Id,
            CreatedAt = DateTime.Now
        };
        foreach (var line in d.Items)
        {
            var p = products.First(x => x.Id == line.ProductId);
            var need = line.Quantity;
            foreach (var s in p.Stocks.OrderBy(s => s.WarehouseId))
            {
                if (need <= 0) break;
                var free = s.Quantity - s.Reserved;
                if (free <= 0) continue;
                var take = Math.Min(free, need);
                s.Reserved += take;
                need -= take;
            }
            order.OrderItems.Add(new OrderItem
            {
                ProductId = p.Id,
                Quantity = line.Quantity,
                Price = Pricing.FinalPrice(p.RetailPrice, p.DiscountPercent)
            });
        }
        db.Orders.Add(order);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return Created($"/api/orders/{order.Id}", new { id = order.Id });
    }

    // Меняет пункт выдачи заказа. Состав заказа не редактируется (чтобы не нарушить резервы на складах).
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, UpdateOrderDto d)
    {
        var order = await db.Orders.FindAsync(id);
        if (order == null) return NotFound(new { error = "Заказ не найден" });
        if (!await db.PickupPoints.AnyAsync(p => p.Id == d.PickupPointId))
            return BadRequest(new { error = "Пункт выдачи не найден" });
        order.PickupPointId = d.PickupPointId;
        await db.SaveChangesAsync();
        return Ok(new { id = order.Id, pickupPointId = order.PickupPointId });
    }

    // Удаляет заказ. Если он не отменён и не выдан, резерв возвращается на склады.
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        var order = await db.Orders
            .Include(o => o.OrderItems)
            .Include(o => o.Status)
            .FirstOrDefaultAsync(o => o.Id == id);
        if (order == null) return NotFound(new { error = "Заказ не найден" });

        await using var tx = await db.Database.BeginTransactionAsync();
        if (!OrderStatusNames.IsCancelled(order.Status.Name) && !OrderStatusNames.IsDelivered(order.Status.Name))
            await StockOperations.ReleaseReservedAsync(db, order.OrderItems);
        db.Orders.Remove(order);   // позиции заказа удаляются каскадом
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return NoContent();
    }
}
