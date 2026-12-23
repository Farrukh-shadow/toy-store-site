using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ToyStore.Api.Infrastructure;
using ToyStore.Api.Models;

namespace ToyStore.Api.Controllers;

// Полное управление заказами администратором: создание, изменение доставки и состава, удаление.
// Просмотр заказов: GET /api/orders (для manager и admin), смена статуса: PUT /api/orders/{id}/status (admin).
[ApiController, Route("api/admin/orders"), Authorize(Roles = "admin")]
public class AdminOrdersController(ToyStoreContext db) : ControllerBase
{
    public record OrderLineDto(int ProductId, int Quantity);
    public record CreateOrderForUserDto(int UserId, int? PickupPointId, List<OrderLineDto>? Items);
    public record UpdateOrderDto(int? PickupPointId, string? DeliveryAddress = null, decimal? DeliveryLatitude = null, decimal? DeliveryLongitude = null, List<OrderLineDto>? Items = null);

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

        await using var tx = await db.Database.BeginTransactionAsync();
        var user = await db.Users
            .FromSqlInterpolated($"SELECT * FROM users WHERE id = {d.UserId} FOR UPDATE")
            .FirstOrDefaultAsync();
        if (user == null)
            return BadRequest(new { error = "Пользователь не найден" });

        PickupPoint? pickupPoint = null;
        if (d.PickupPointId.HasValue)
        {
            pickupPoint = await db.PickupPoints.FindAsync(d.PickupPointId.Value);
            if (pickupPoint == null)
                return BadRequest(new { error = "Пункт выдачи не найден" });
        }
        else if (string.IsNullOrWhiteSpace(user.Address))
        {
            return BadRequest(new { error = "У выбранного пользователя не сохранён адрес доставки" });
        }

        var products = await db.Products.Include(p => p.Stocks).Where(p => ids.Contains(p.Id)).ToListAsync();
        if (products.Count != ids.Count)
            return BadRequest(new { error = "Один из товаров не найден" });

        foreach (var line in d.Items)
        {
            var p = products.First(x => x.Id == line.ProductId);
            var available = p.Stocks.Sum(st => st.Quantity - st.Reserved);
            if (line.Quantity > available)
                return Conflict(new { error = $"Недостаточно товара «{p.Name}» (доступно {available})" });
        }

        var total = d.Items.Sum(line =>
        {
            var product = products.First(p => p.Id == line.ProductId);
            return Pricing.FinalPrice(product.RetailPrice, product.DiscountPercent) * line.Quantity;
        });
        if (user.WalletBalance < total)
            return StatusCode(402, new
            {
                error = $"Недостаточно средств на SCP-карте выбранного пользователя. Нужно {total:N2} ₽, доступно {user.WalletBalance:N2} ₽.",
                balance = user.WalletBalance,
                required = total,
                shortfall = total - user.WalletBalance
            });

        var statuses = await db.OrderStatuses.ToListAsync();
        var status = statuses.FirstOrDefault(st => OrderStatusNames.IsNew(st.Name))
                     ?? statuses.OrderBy(st => st.Id).FirstOrDefault();
        if (status == null)
            return StatusCode(500, new { error = "Справочник статусов заказов пуст" });

        var order = new Order
        {
            UserId = d.UserId,
            PickupPointId = pickupPoint?.Id,
            DeliveryAddress = pickupPoint == null ? user.Address : null,
            DeliveryLatitude = pickupPoint == null ? user.AddressLatitude : null,
            DeliveryLongitude = pickupPoint == null ? user.AddressLongitude : null,
            StatusId = status.Id,
            CreatedAt = DateTime.Now
        };
        foreach (var line in d.Items)
        {
            var product = products.First(p => p.Id == line.ProductId);
            var need = line.Quantity;
            foreach (var stock in product.Stocks.OrderBy(st => st.WarehouseId))
            {
                if (need <= 0) break;
                var free = stock.Quantity - stock.Reserved;
                if (free <= 0) continue;
                var take = Math.Min(free, need);
                stock.Reserved += take;
                need -= take;
            }
            order.OrderItems.Add(new OrderItem
            {
                ProductId = product.Id,
                Quantity = line.Quantity,
                Price = Pricing.FinalPrice(product.RetailPrice, product.DiscountPercent)
            });
        }

        user.WalletBalance -= total;
        db.Orders.Add(order);
        await db.SaveChangesAsync();

        db.WalletTransactions.Add(new WalletTransaction
        {
            UserId = d.UserId,
            OrderId = order.Id,
            Type = "purchase",
            Amount = total,
            Provider = "SCP Wallet",
            Description = $"Оплата заказа №{order.Id} (создан администратором)",
            CreatedAt = DateTime.Now
        });
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return Created($"/api/orders/{order.Id}", new { id = order.Id, paid = total });
    }

    // Обновляет адрес/пункт доставки и/или состав заказа с пересчётом складских резервов.
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, UpdateOrderDto d)
    {
        var order = await db.Orders.Include(o => o.OrderItems).Include(o => o.Status)
            .FirstOrDefaultAsync(o => o.Id == id);
        if (order == null) return NotFound(new { error = "Заказ не найден" });

        if (d.PickupPointId.HasValue)
        {
            if (!await db.PickupPoints.AnyAsync(p => p.Id == d.PickupPointId.Value))
                return BadRequest(new { error = "Пункт выдачи не найден" });
            order.PickupPointId = d.PickupPointId.Value;
            order.DeliveryAddress = null;
            order.DeliveryLatitude = null;
            order.DeliveryLongitude = null;
        }
        else if (d.DeliveryAddress != null)
        {
            var address = d.DeliveryAddress.Trim();
            if (string.IsNullOrWhiteSpace(address) || address.Length > 300)
                return BadRequest(new { error = "Укажите адрес доставки (до 300 символов)" });
            if ((d.DeliveryLatitude.HasValue && !d.DeliveryLongitude.HasValue) ||
                (!d.DeliveryLatitude.HasValue && d.DeliveryLongitude.HasValue) ||
                (d.DeliveryLatitude is < -90 or > 90) ||
                (d.DeliveryLongitude is < -180 or > 180))
                return BadRequest(new { error = "Некорректные координаты адреса" });

            order.PickupPointId = null;
            order.DeliveryAddress = address;
            order.DeliveryLatitude = d.DeliveryLatitude;
            order.DeliveryLongitude = d.DeliveryLongitude;
        }

        if (d.Items != null)
        {
            if (d.Items.Count == 0)
                return BadRequest(new { error = "В заказе должна остаться хотя бы одна позиция" });
            if (d.Items.Any(i => i.Quantity < 1 || i.Quantity > 9999))
                return BadRequest(new { error = "Количество товара должно быть от 1 до 9999" });
            if (d.Items.Select(i => i.ProductId).Distinct().Count() != d.Items.Count)
                return BadRequest(new { error = "Один товар указан несколько раз" });
            if (OrderStatusNames.IsCancelled(order.Status.Name) || OrderStatusNames.IsDelivered(order.Status.Name))
                return Conflict(new { error = "Состав отменённого или выданного заказа менять нельзя" });

            var productIds = d.Items.Select(i => i.ProductId).ToList();
            var products = await db.Products.Include(p => p.Stocks)
                .Where(p => productIds.Contains(p.Id)).ToListAsync();
            if (products.Count != productIds.Count)
                return BadRequest(new { error = "Один из товаров не найден" });

            await using var tx = await db.Database.BeginTransactionAsync();
            await StockOperations.ReleaseReservedAsync(db, order.OrderItems);
            foreach (var line in d.Items)
            {
                var product = products.First(p => p.Id == line.ProductId);
                var available = product.Stocks.Sum(st => st.Quantity - st.Reserved);
                if (line.Quantity > available)
                    return Conflict(new { error = $"Недостаточно товара «{product.Name}» (доступно {available})" });
            }

            foreach (var line in d.Items)
            {
                var product = products.First(p => p.Id == line.ProductId);
                var remaining = line.Quantity;
                foreach (var stock in product.Stocks.OrderBy(st => st.WarehouseId))
                {
                    if (remaining <= 0) break;
                    var free = stock.Quantity - stock.Reserved;
                    if (free <= 0) continue;
                    var reserved = Math.Min(free, remaining);
                    stock.Reserved += reserved;
                    remaining -= reserved;
                }
            }

            var existingLines = order.OrderItems.ToDictionary(i => i.ProductId);
            var requestedIds = d.Items.Select(i => i.ProductId).ToHashSet();
            foreach (var oldLine in order.OrderItems.Where(i => !requestedIds.Contains(i.ProductId)).ToList())
                db.OrderItems.Remove(oldLine);

            foreach (var line in d.Items)
            {
                var product = products.First(p => p.Id == line.ProductId);
                if (existingLines.TryGetValue(line.ProductId, out var existingLine))
                {
                    existingLine.Quantity = line.Quantity;
                    existingLine.Price = Pricing.FinalPrice(product.RetailPrice, product.DiscountPercent);
                }
                else
                {
                    order.OrderItems.Add(new OrderItem
                    {
                        OrderId = order.Id,
                        ProductId = product.Id,
                        Quantity = line.Quantity,
                        Price = Pricing.FinalPrice(product.RetailPrice, product.DiscountPercent)
                    });
                }
            }
            var paidTotal = (await db.WalletTransactions
                .Where(t => t.OrderId == order.Id && t.Type == "purchase")
                .SumAsync(t => (decimal?)t.Amount) ?? 0m)
                - (await db.WalletTransactions
                    .Where(t => t.OrderId == order.Id && t.Type == "refund")
                    .SumAsync(t => (decimal?)t.Amount) ?? 0m);
            var updatedTotal = d.Items.Sum(line =>
            {
                var product = products.First(p => p.Id == line.ProductId);
                return Pricing.FinalPrice(product.RetailPrice, product.DiscountPercent) * line.Quantity;
            });
            var difference = updatedTotal - paidTotal;

            if (paidTotal > 0m && difference != 0m)
            {
                var walletUser = await db.Users
                    .FromSqlInterpolated($"SELECT * FROM users WHERE id = {order.UserId} FOR UPDATE")
                    .FirstOrDefaultAsync();
                if (walletUser == null)
                    return NotFound(new { error = "Пользователь заказа не найден" });

                if (difference > 0m)
                {
                    if (walletUser.WalletBalance < difference)
                        return StatusCode(402, new
                        {
                            error = $"Для изменения заказа не хватает {difference:N2} ₽ на SCP-карте пользователя.",
                            balance = walletUser.WalletBalance,
                            required = difference
                        });
                    walletUser.WalletBalance -= difference;
                    db.WalletTransactions.Add(new WalletTransaction
                    {
                        UserId = order.UserId, OrderId = order.Id, Type = "purchase",
                        Amount = difference, Provider = "SCP Wallet",
                        Description = $"Доплата к заказу №{order.Id}", CreatedAt = DateTime.Now
                    });
                }
                else
                {
                    var refundAmount = -difference;
                    walletUser.WalletBalance += refundAmount;
                    db.WalletTransactions.Add(new WalletTransaction
                    {
                        UserId = order.UserId, OrderId = order.Id, Type = "refund",
                        Amount = refundAmount, Provider = "SCP Wallet",
                        Description = $"Возврат разницы после изменения заказа №{order.Id}", CreatedAt = DateTime.Now
                    });
                }
            }

            await db.SaveChangesAsync();
            await tx.CommitAsync();
        }
        else
        {
            await db.SaveChangesAsync();
        }
        return Ok(new { id = order.Id, pickupPointId = order.PickupPointId, deliveryAddress = order.DeliveryAddress });
    }

    private async Task RefundWalletPaymentAsync(Order order)
    {
        var paid = (await db.WalletTransactions
            .Where(t => t.OrderId == order.Id && t.Type == "purchase")
            .SumAsync(t => (decimal?)t.Amount) ?? 0m)
            - (await db.WalletTransactions
                .Where(t => t.OrderId == order.Id && t.Type == "refund")
                .SumAsync(t => (decimal?)t.Amount) ?? 0m);
        if (paid <= 0m)
            return;

        var user = await db.Users
            .FromSqlInterpolated($"SELECT * FROM users WHERE id = {order.UserId} FOR UPDATE")
            .FirstOrDefaultAsync();
        if (user == null)
            throw new InvalidOperationException("Не найден владелец оплаченного заказа.");

        user.WalletBalance += paid;
        db.WalletTransactions.Add(new WalletTransaction
        {
            UserId = order.UserId, OrderId = order.Id, Type = "refund",
            Amount = paid, Provider = "SCP Wallet",
            Description = $"Возврат после удаления заказа №{order.Id} администратором",
            CreatedAt = DateTime.Now
        });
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
        if (!OrderStatusNames.IsDelivered(order.Status.Name))
            await RefundWalletPaymentAsync(order);
        db.Orders.Remove(order);   // позиции заказа удаляются каскадом
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return NoContent();
    }
}
