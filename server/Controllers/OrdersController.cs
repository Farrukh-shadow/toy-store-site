using System.Linq.Expressions;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ToyStore.Api.Models;

namespace ToyStore.Api.Controllers;

[ApiController, Route("api")]
public class OrdersController(ToyStoreContext db) : ControllerBase
{
    public record CreateDto(int PickupPointId);
    public record UpdateDto(int StatusId, int PickupPointId);
    public record OrderItemView(int ProductId, string Name, int Quantity, decimal Price);
    public record OrderView(int Id, DateTime? CreatedAt, string Status, int StatusId, string Customer, string Email,
        string PickupPoint, string PickupAddress, decimal Total, List<OrderItemView> Items);

    static readonly Expression<Func<Order, OrderView>> View = o => new OrderView(
        o.Id, o.CreatedAt, o.Status.Name, o.StatusId, o.User.FullName, o.User.Email,
        o.PickupPoint.Name, o.PickupPoint.Address,
        o.OrderItems.Sum(i => i.Quantity * i.Price),
        o.OrderItems.Select(i => new OrderItemView(i.ProductId, i.Product.Name, i.Quantity, i.Price)).ToList());

    private int UserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    [Authorize, HttpGet("order-statuses")]
    public async Task<IActionResult> Statuses() =>
        Ok(await db.OrderStatuses.OrderBy(s => s.Id).Select(s => new { s.Id, s.Name }).ToListAsync());

    // Оформление заказа из корзины
    [Authorize(Roles = "client,admin"), HttpPost("orders")]
    public async Task<IActionResult> Create(CreateDto d)
    {
        var uid = UserId;
        if (!await db.PickupPoints.AnyAsync(p => p.Id == d.PickupPointId))
            return BadRequest(new { error = "Выберите пункт выдачи" });
        var cart = await db.CartItems.Where(c => c.UserId == uid).Include(c => c.Product).ToListAsync();
        if (cart.Count == 0) return BadRequest(new { error = "Корзина пуста" });

        await using var tx = await db.Database.BeginTransactionAsync();
        var status = await db.OrderStatuses.FirstAsync(s => s.Name == "Новый");
        var order = new Order { UserId = uid, PickupPointId = d.PickupPointId, StatusId = status.Id };

        foreach (var c in cart)
        {
            var stocks = await db.Stocks.Where(s => s.ProductId == c.ProductId)
                .OrderByDescending(s => s.Quantity - s.Reserved).ToListAsync();
            if (stocks.Sum(s => s.Quantity - s.Reserved) < c.Quantity)
                return BadRequest(new { error = $"Товара «{c.Product.Name}» недостаточно на складах" });

            var need = c.Quantity;                       // списываем со складов по очереди
            foreach (var s in stocks)
            {
                if (need == 0) break;
                var take = Math.Min(need, s.Quantity - s.Reserved);
                s.Quantity -= take;
                need -= take;
            }
            order.OrderItems.Add(new OrderItem
            {
                ProductId = c.ProductId,
                Quantity = c.Quantity,
                Price = Math.Round(c.Product.RetailPrice * (100 - c.Product.DiscountPercent) / 100m, 2)
            });
        }
        db.Orders.Add(order);
        db.CartItems.RemoveRange(cart);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return Ok(new { order.Id });
    }

    // Мои заказы (клиент)
    [Authorize(Roles = "client,admin"), HttpGet("orders/my")]
    public async Task<IActionResult> My()
    {
        var uid = UserId;
        return Ok(await db.Orders.Where(o => o.UserId == uid)
            .OrderByDescending(o => o.CreatedAt).Select(View).ToListAsync());
    }

    // Все заказы (менеджер, админ), необязательный фильтр ?statusId=
    [Authorize(Roles = "manager,admin"), HttpGet("orders")]
    public async Task<IActionResult> All(int? statusId)
    {
        var q = db.Orders.AsQueryable();
        if (statusId != null) q = q.Where(o => o.StatusId == statusId);
        return Ok(await q.OrderByDescending(o => o.CreatedAt).Select(View).ToListAsync());
    }

    [Authorize, HttpGet("orders/{id:int}")]
    public async Task<IActionResult> Get(int id)
    {
        var o = await db.Orders.Where(x => x.Id == id).Select(x => new { x.UserId, View = View.Compile()(x) })
            .FirstOrDefaultAsync();
        return Ok(o);
    }

    //Изменение статуса и пункта выдачи (админ)
    [Authorize(Roles = "admin"), HttpPut("orders/{id:int}")]
    public async Task<IActionResult> Update(int id, UpdateDto d)
    {
        var o = await db.Orders.FindAsync(id);
        if (o == null) return NotFound(new { error = "Заказ не найден" });
        if (!await db.OrderStatuses.AnyAsync(s => s.Id == d.StatusId)) return BadRequest(new { error = "Неверный статус" });
        if (!await db.PickupPoints.AnyAsync(p => p.Id == d.PickupPointId)) return BadRequest(new { error = "Неверный пункт выдачи" });
        o.StatusId = d.StatusId;
        o.PickupPointId = d.PickupPointId;
        await db.SaveChangesAsync();
        return Ok(new { ok = true });
    }

    //Удаление заказа (админ)
    [Authorize(Roles = "admin"), HttpDelete("orders/{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        var o = await db.Orders.FindAsync(id);
        if (o == null) return NotFound(new { error = "Заказ не найден" });
        db.Orders.Remove(o);
        await db.SaveChangesAsync();
        return Ok(new { ok = true });
    }
}