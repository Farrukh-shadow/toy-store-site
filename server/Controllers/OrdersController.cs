using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ToyStore.Api.Infrastructure;
using ToyStore.Api.Models;

namespace ToyStore.Api.Controllers;

[ApiController, Route("api/orders"), Authorize]
public class OrdersController(ToyStoreContext db) : ControllerBase
{
    public record CreateOrderDto(int? PickupPointId = null);
    public record UpdateOrderStatusDto(int? StatusId, string? Status);

    public record OrderItemDto(
        int ProductId,
        string Sku,
        string Name,
        string? ImageUrl,
        int Quantity,
        decimal Price,
        decimal Sum);

    public record OrderStatusDto(int Id, string Name);

    public record CustomerDto(int Id, string FullName, string Email);

    public record PickupPointDto(int Id, string Name, string Address, string? Phone);

    public record OrderDto(
        int Id,
        DateTime? CreatedAt,
        OrderStatusDto Status,
        PickupPointDto? PickupPoint,
        string? DeliveryAddress,
        decimal? DeliveryLatitude,
        decimal? DeliveryLongitude,
        List<OrderItemDto> Items,
        int TotalQuantity,
        decimal Total,
        CustomerDto Customer);

    private bool IsStaff => User.IsInRole("admin") || User.IsInRole("manager");

    [AllowAnonymous, HttpGet("statuses")]
    public async Task<IActionResult> Statuses() =>
        Ok(await db.OrderStatuses.OrderBy(s => s.Id).Select(s => new { s.Id, s.Name }).ToListAsync());

    [Authorize(Roles = "client,admin"), HttpPost]
    public async Task<IActionResult> Create(CreateOrderDto d)
    {
        var userId = User.GetUserId();
        await using var tx = await db.Database.BeginTransactionAsync();

        // Lock the wallet row so two simultaneous checkouts cannot spend the same balance.
        var user = await db.Users
            .FromSqlInterpolated($"SELECT * FROM users WHERE id = {userId} FOR UPDATE")
            .FirstOrDefaultAsync();
        if (user == null)
            return NotFound(new { error = "Пользователь не найден" });

        PickupPoint? pickupPoint = null;
        if (d.PickupPointId.HasValue)
        {
            pickupPoint = await db.PickupPoints.FindAsync(d.PickupPointId.Value);
            if (pickupPoint == null)
                return BadRequest(new { error = "Пункт выдачи не найден" });
        }
        else if (string.IsNullOrWhiteSpace(user.Address))
        {
            return BadRequest(new { error = "Сначала укажите адрес доставки в личном кабинете" });
        }

        var cart = await db.CartItems
            .Where(c => c.UserId == userId)
            .Include(c => c.Product).ThenInclude(p => p.Stocks)
            .ToListAsync();
        if (cart.Count == 0)
            return BadRequest(new { error = "Корзина пуста" });

        foreach (var item in cart)
        {
            var available = item.Product.Stocks.Sum(st => st.Quantity - st.Reserved);
            if (item.Quantity > available)
                return Conflict(new { error = $"Недостаточно товара «{item.Product.Name}» в наличии (доступно {available})" });
        }

        var total = cart.Sum(item =>
            Pricing.FinalPrice(item.Product.RetailPrice, item.Product.DiscountPercent) * item.Quantity);
        if (user.WalletBalance < total)
        {
            return StatusCode(402, new
            {
                error = $"Недостаточно средств на SCP-карте. Нужно {total:N2} ₽, доступно {user.WalletBalance:N2} ₽.",
                balance = user.WalletBalance,
                required = total,
                shortfall = total - user.WalletBalance
            });
        }

        var statuses = await db.OrderStatuses.ToListAsync();
        var initialStatus = statuses.FirstOrDefault(st => OrderStatusNames.IsNew(st.Name))
                            ?? statuses.OrderBy(st => st.Id).FirstOrDefault();
        if (initialStatus == null)
            return StatusCode(500, new { error = "Справочник статусов заказов пуст" });

        foreach (var item in cart)
        {
            var need = item.Quantity;
            foreach (var stock in item.Product.Stocks.OrderBy(st => st.WarehouseId))
            {
                if (need <= 0) break;
                var free = stock.Quantity - stock.Reserved;
                if (free <= 0) continue;
                var take = Math.Min(free, need);
                stock.Reserved += take;
                need -= take;
            }
        }

        var order = new Order
        {
            UserId = userId,
            PickupPointId = pickupPoint?.Id,
            DeliveryAddress = pickupPoint == null ? user.Address : null,
            DeliveryLatitude = pickupPoint == null ? user.AddressLatitude : null,
            DeliveryLongitude = pickupPoint == null ? user.AddressLongitude : null,
            StatusId = initialStatus.Id,
            CreatedAt = DateTime.Now
        };
        foreach (var item in cart)
        {
            order.OrderItems.Add(new OrderItem
            {
                ProductId = item.ProductId,
                Quantity = item.Quantity,
                Price = Pricing.FinalPrice(item.Product.RetailPrice, item.Product.DiscountPercent)
            });
        }

        user.WalletBalance -= total;
        db.Orders.Add(order);
        db.CartItems.RemoveRange(cart);
        await db.SaveChangesAsync();

        db.WalletTransactions.Add(new WalletTransaction
        {
            UserId = userId,
            OrderId = order.Id,
            Type = "purchase",
            Amount = total,
            Provider = "SCP Wallet",
            Description = $"Оплата заказа №{order.Id}",
            CreatedAt = DateTime.Now
        });
        await db.SaveChangesAsync();
        await tx.CommitAsync();

        var dto = (await ProjectOrdersAsync(db.Orders.Where(o => o.Id == order.Id))).First();
        return Created($"/api/orders/{order.Id}", dto);
    }

    [HttpGet]
    public async Task<IActionResult> List(string? status, int? userId, int page = 1, int pageSize = 20)
    {
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = db.Orders.AsQueryable();
        if (IsStaff)
        {
            if (userId != null)
                query = query.Where(o => o.UserId == userId);
        }
        else
        {
            var me = User.GetUserId();
            query = query.Where(o => o.UserId == me);
        }

        if (!string.IsNullOrWhiteSpace(status))
        {
            var s = status.Trim();
            var matchingIds = (await db.OrderStatuses.ToListAsync())
                .Where(x => string.Equals(x.Name, s, StringComparison.OrdinalIgnoreCase))
                .Select(x => x.Id)
                .ToList();
            query = query.Where(o => matchingIds.Contains(o.StatusId));
        }

        var total = await query.CountAsync();
        var orders = await ProjectOrdersAsync(query
            .OrderByDescending(o => o.CreatedAt)
            .ThenByDescending(o => o.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize));

        return Ok(new { total, page, pageSize, items = orders });
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Get(int id)
    {
        var order = await db.Orders.AsNoTracking()
            .Where(o => o.Id == id)
            .Select(o => new { o.Id, o.UserId })
            .FirstOrDefaultAsync();
        if (order == null)
            return NotFound(new { error = "Заказ не найден" });
        if (order.UserId != User.GetUserId() && !IsStaff)
            return StatusCode(403, new { error = "Нет доступа к этому заказу" });

        var dto = (await ProjectOrdersAsync(db.Orders.Where(o => o.Id == id))).FirstOrDefault();
        return dto == null ? NotFound(new { error = "Заказ не найден" }) : Ok(dto);
    }

    [Authorize(Roles = "client,admin"), HttpPost("{id:int}/cancel")]
    public async Task<IActionResult> Cancel(int id)
    {
        var order = await db.Orders
            .Include(o => o.OrderItems)
            .Include(o => o.Status)
            .FirstOrDefaultAsync(o => o.Id == id);
        if (order == null)
            return NotFound(new { error = "Заказ не найден" });
        if (order.UserId != User.GetUserId() && !IsStaff)
            return StatusCode(403, new { error = "Нет доступа к этому заказу" });
        if (OrderStatusNames.IsCancelled(order.Status.Name))
            return Conflict(new { error = "Заказ уже отменён" });
        if (OrderStatusNames.IsDelivered(order.Status.Name))
            return Conflict(new { error = "Доставленный заказ нельзя отменить" });

        var statuses = await db.OrderStatuses.ToListAsync();
        var cancelled = statuses.FirstOrDefault(s => OrderStatusNames.IsCancelled(s.Name));
        if (cancelled == null)
            return StatusCode(500, new { error = "В справочнике статусов отсутствует статус cancelled" });

        await using var tx = await db.Database.BeginTransactionAsync();
        await ReleaseReservedAsync(order.OrderItems);
        await RefundWalletPaymentAsync(order);
        order.StatusId = cancelled.Id;
        await db.SaveChangesAsync();
        await tx.CommitAsync();

        var dto = (await ProjectOrdersAsync(db.Orders.Where(o => o.Id == id))).FirstOrDefault();
        return dto == null ? NotFound(new { error = "Заказ не найден" }) : Ok(dto);
    }

    [Authorize(Roles = "admin"), HttpPut("{id:int}/status")]
    public async Task<IActionResult> UpdateStatus(int id, UpdateOrderStatusDto d)
    {
        var order = await db.Orders
            .Include(o => o.OrderItems)
            .Include(o => o.Status)
            .FirstOrDefaultAsync(o => o.Id == id);
        if (order == null)
            return NotFound(new { error = "Заказ не найден" });

        OrderStatus? newStatus = null;
        if (d.StatusId is int statusId)
        {
            newStatus = await db.OrderStatuses.FindAsync(statusId);
        }
        else if (!string.IsNullOrWhiteSpace(d.Status))
        {
            var name = d.Status.Trim();
            newStatus = (await db.OrderStatuses.ToListAsync())
                .FirstOrDefault(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase));
        }

        if (newStatus == null)
            return BadRequest(new { error = "Укажите существующий статус (statusId или status)" });

        var wasCancelled = OrderStatusNames.IsCancelled(order.Status.Name);
        var willBeCancelled = OrderStatusNames.IsCancelled(newStatus.Name);
        if (wasCancelled && !willBeCancelled)
            return Conflict(new { error = "Нельзя изменить статус отменённого заказа" });

        var wasDelivered = OrderStatusNames.IsDelivered(order.Status.Name);
        var willBeDelivered = OrderStatusNames.IsDelivered(newStatus.Name);
        if (wasDelivered && !willBeDelivered)
            return Conflict(new { error = "Нельзя изменить статус выданного заказа" });

        if (newStatus.Id == order.StatusId)
        {
            var current = (await ProjectOrdersAsync(db.Orders.Where(o => o.Id == id))).FirstOrDefault();
            return current == null ? NotFound(new { error = "Заказ не найден" }) : Ok(current);
        }

        await using var tx = await db.Database.BeginTransactionAsync();
        if (willBeCancelled)
        {
            await ReleaseReservedAsync(order.OrderItems);
            await RefundWalletPaymentAsync(order);
        }
        else if (willBeDelivered)
            await StockOperations.FinalizeDeliveredAsync(db, order.OrderItems);   // товар ушёл со склада
        order.StatusId = newStatus.Id;
        await db.SaveChangesAsync();
        await tx.CommitAsync();

        var dto = (await ProjectOrdersAsync(db.Orders.Where(o => o.Id == id))).FirstOrDefault();
        return dto == null ? NotFound(new { error = "Заказ не найден" }) : Ok(dto);
    }

    // Возвращает деньги на SCP-баланс при отмене оплаченного заказа.
    private async Task RefundWalletPaymentAsync(Order order)
    {
        var paidAmount = (await db.WalletTransactions
            .Where(t => t.OrderId == order.Id && t.Type == "purchase")
            .SumAsync(t => (decimal?)t.Amount) ?? 0m)
            - (await db.WalletTransactions
                .Where(t => t.OrderId == order.Id && t.Type == "refund")
                .SumAsync(t => (decimal?)t.Amount) ?? 0m);
        if (paidAmount <= 0m)
            return; // Администратор мог создать неоплаченный вручную заказ.

        var user = await db.Users
            .FromSqlInterpolated($"SELECT * FROM users WHERE id = {order.UserId} FOR UPDATE")
            .FirstOrDefaultAsync();
        if (user == null)
            throw new InvalidOperationException("Не найден владелец оплаченного заказа.");

        user.WalletBalance += paidAmount;
        db.WalletTransactions.Add(new WalletTransaction
        {
            UserId = order.UserId,
            OrderId = order.Id,
            Type = "refund",
            Amount = paidAmount,
            Provider = "SCP Wallet",
            Description = $"Возврат за отмену заказа №{order.Id}",
            CreatedAt = DateTime.Now
        });
    }

    /// <summary>Возвращает зарезервированное количество обратно на склады.</summary>
    private async Task ReleaseReservedAsync(IEnumerable<OrderItem> items)
    {
        foreach (var item in items)
        {
            var need = item.Quantity;
            var stocks = await db.Stocks
                .Where(s => s.ProductId == item.ProductId && s.Reserved > 0)
                .OrderByDescending(s => s.Reserved)
                .ToListAsync();
            foreach (var stock in stocks)
            {
                if (need <= 0) break;
                var take = Math.Min(stock.Reserved, need);
                stock.Reserved -= take;
                need -= take;
            }
        }
    }

    private async Task<List<OrderDto>> ProjectOrdersAsync(IQueryable<Order> query)
    {
        var raw = await query.Select(o => new
        {
            o.Id,
            o.CreatedAt,
            Status = new { o.Status.Id, o.Status.Name },
            Customer = new { o.User.Id, o.User.FullName, o.User.Email },
            PickupPoint = o.PickupPoint == null ? null : new { o.PickupPoint.Id, o.PickupPoint.Name, o.PickupPoint.Address, o.PickupPoint.Phone },
            o.DeliveryAddress,
            o.DeliveryLatitude,
            o.DeliveryLongitude,
            Items = o.OrderItems.Select(i => new
            {
                i.ProductId,
                Sku = i.Product.Sku,
                Name = i.Product.Name,
                ImageUrl = i.Product.ImageUrl,
                i.Quantity,
                i.Price
            }).ToList()
        }).ToListAsync();

        return raw.Select(o =>
        {
            var items = o.Items.Select(i => new OrderItemDto(
                i.ProductId, i.Sku, i.Name, i.ImageUrl, i.Quantity, i.Price, i.Price * i.Quantity)).ToList();
            return new OrderDto(
                o.Id,
                o.CreatedAt,
                new OrderStatusDto(o.Status.Id, o.Status.Name),
                o.PickupPoint == null ? null : new PickupPointDto(o.PickupPoint.Id, o.PickupPoint.Name, o.PickupPoint.Address, o.PickupPoint.Phone),
                o.DeliveryAddress,
                o.DeliveryLatitude,
                o.DeliveryLongitude,
                items,
                items.Sum(i => i.Quantity),
                items.Sum(i => i.Sum),
                new CustomerDto(o.Customer.Id, o.Customer.FullName, o.Customer.Email));
        }).ToList();
    }
}
