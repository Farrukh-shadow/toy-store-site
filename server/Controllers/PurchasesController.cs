using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ToyStore.Api.Infrastructure;
using ToyStore.Api.Models;

namespace ToyStore.Api.Controllers;

// Личный кабинет: покупки (товары из выданных заказов)
[ApiController, Route("api/account/purchases"), Authorize(Roles = "client,admin")]
public class PurchasesController(ToyStoreContext db) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List()
    {
        var userId = User.GetUserId();
        var rows = await db.OrderItems
            .Where(i => i.Order.UserId == userId)
            .Select(i => new
            {
                i.OrderId,
                Date = i.Order.CreatedAt,
                Status = i.Order.Status.Name,
                i.ProductId,
                i.Product.Sku,
                ProductName = i.Product.Name,
                i.Product.ImageUrl,
                i.Quantity,
                i.Price,
                Reviewed = i.Product.Reviews.Any(r => r.UserId == userId)
            }).ToListAsync();

        var items = rows
            .Where(r => OrderStatusNames.IsDelivered(r.Status))
            .OrderByDescending(r => r.Date).ThenByDescending(r => r.OrderId)
            .Select(r => new
            {
                r.OrderId, r.Date, r.ProductId, r.Sku, r.ProductName, r.ImageUrl,
                r.Quantity, r.Price, Sum = r.Price * r.Quantity, r.Reviewed
            }).ToList();
        return Ok(items);
    }
}
