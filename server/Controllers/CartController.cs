using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ToyStore.Api.Infrastructure;
using ToyStore.Api.Models;

namespace ToyStore.Api.Controllers;

[ApiController, Route("api/cart"), Authorize(Roles = "client,admin")]
public class CartController(ToyStoreContext db) : ControllerBase
{
    public record AddCartItemDto(int ProductId, int Quantity = 1);
    public record UpdateCartItemDto(int Quantity);

    public record CartItemDto(
        int ProductId,
        string Sku,
        string Name,
        string? ImageUrl,
        decimal Price,
        int DiscountPercent,
        decimal FinalPrice,
        int Quantity,
        int Available,
        decimal Sum);

    public record CartDto(List<CartItemDto> Items, int TotalQuantity, decimal Total);

    [HttpGet]
    public async Task<IActionResult> Get() => Ok(await BuildCartAsync(User.GetUserId()));

    [HttpPost("items")]
    public async Task<IActionResult> AddItem(AddCartItemDto d)
    {
        if (d.Quantity < 1 || d.Quantity > 9999)
            return BadRequest(new { error = "Количество должно быть от 1 до 9999" });

        var userId = User.GetUserId();
        var product = await db.Products.Include(p => p.Stocks).FirstOrDefaultAsync(p => p.Id == d.ProductId);
        if (product == null)
            return NotFound(new { error = "Товар не найден" });

        var available = product.Stocks.Sum(s => s.Quantity - s.Reserved);
        if (available <= 0)
            return Conflict(new { error = "Товара нет в наличии" });

        var item = await db.CartItems.FindAsync(userId, d.ProductId);
        var newQuantity = (item?.Quantity ?? 0) + d.Quantity;
        if (newQuantity > available)
            return Conflict(new { error = $"Недостаточно товара на складе (доступно {available})" });

        if (item == null)
            db.CartItems.Add(new CartItem { UserId = userId, ProductId = d.ProductId, Quantity = newQuantity });
        else
            item.Quantity = newQuantity;

        await db.SaveChangesAsync();
        return Ok(await BuildCartAsync(userId));
    }

    [HttpPut("items/{productId:int}")]
    public async Task<IActionResult> UpdateItem(int productId, UpdateCartItemDto d)
    {
        if (d.Quantity < 1 || d.Quantity > 9999)
            return BadRequest(new { error = "Количество должно быть от 1 до 9999. Для удаления позиции используйте DELETE" });

        var userId = User.GetUserId();
        var item = await db.CartItems.Include(c => c.Product).ThenInclude(p => p.Stocks)
            .FirstOrDefaultAsync(c => c.UserId == userId && c.ProductId == productId);
        if (item == null)
            return NotFound(new { error = "Товар отсутствует в корзине" });

        var available = item.Product.Stocks.Sum(s => s.Quantity - s.Reserved);
        if (d.Quantity > available)
            return Conflict(new { error = $"Недостаточно товара на складе (доступно {available})" });

        item.Quantity = d.Quantity;
        await db.SaveChangesAsync();
        return Ok(await BuildCartAsync(userId));
    }

    [HttpDelete("items/{productId:int}")]
    public async Task<IActionResult> RemoveItem(int productId)
    {
        var userId = User.GetUserId();
        var item = await db.CartItems.FindAsync(userId, productId);
        if (item == null)
            return NotFound(new { error = "Товар отсутствует в корзине" });

        db.CartItems.Remove(item);
        await db.SaveChangesAsync();
        return Ok(await BuildCartAsync(userId));
    }

    [HttpDelete]
    public async Task<IActionResult> Clear()
    {
        var userId = User.GetUserId();
        var items = await db.CartItems.Where(c => c.UserId == userId).ToListAsync();
        if (items.Count > 0)
        {
            db.CartItems.RemoveRange(items);
            await db.SaveChangesAsync();
        }

        return Ok(await BuildCartAsync(userId));
    }

    private async Task<CartDto> BuildCartAsync(int userId)
    {
        var raw = await db.CartItems
            .Where(c => c.UserId == userId)
            .OrderBy(c => c.Product.Name)
            .Select(c => new
            {
                c.ProductId,
                c.Product.Sku,
                c.Product.Name,
                c.Product.ImageUrl,
                Price = c.Product.RetailPrice,
                c.Product.DiscountPercent,
                c.Quantity,
                Available = c.Product.Stocks.Sum(s => s.Quantity - s.Reserved)
            })
            .ToListAsync();

        var items = raw.Select(c =>
        {
            var finalPrice = Pricing.FinalPrice(c.Price, c.DiscountPercent);
            return new CartItemDto(
                c.ProductId, c.Sku, c.Name, c.ImageUrl,
                c.Price, c.DiscountPercent, finalPrice,
                c.Quantity, c.Available, finalPrice * c.Quantity);
        }).ToList();

        return new CartDto(items, items.Sum(i => i.Quantity), items.Sum(i => i.Sum));
    }
}
