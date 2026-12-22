using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ToyStore.Api.Infrastructure;
using ToyStore.Api.Models;

namespace ToyStore.Api.Controllers;

[ApiController, Route("api/account"), Authorize]
public class AccountController(ToyStoreContext db) : ControllerBase
{
    public record UpdateProfileDto(string FullName);
    public record ChangePasswordDto(string CurrentPassword, string NewPassword);
    public record CreateReviewDto(int ProductId, int Rating, string? Text);
    public record UpdateReviewDto(int Rating, string? Text);

    // ----- Профиль -----

    [HttpGet("profile")]
    public async Task<IActionResult> Profile()
    {
        var userId = User.GetUserId();
        var profile = await db.Users
            .Where(u => u.Id == userId)
            .Select(u => new
            {
                u.Id,
                u.Email,
                u.FullName,
                RoleId = u.RoleId,
                Role = u.Role.Name,
                u.CreatedAt,
                OrdersCount = u.Orders.Count,
                ReviewsCount = u.Reviews.Count,
                FavoritesCount = u.Products.Count,
                CartItemsCount = u.CartItems.Count
            })
            .FirstOrDefaultAsync();

        return profile == null ? NotFound(new { error = "Пользователь не найден" }) : Ok(profile);
    }

    [HttpPut("profile")]
    public async Task<IActionResult> UpdateProfile(UpdateProfileDto d)
    {
        var fullName = (d.FullName ?? "").Trim();
        if (fullName.Length < 2 || fullName.Length > 120)
            return BadRequest(new { error = "Укажите имя (от 2 до 120 символов)" });

        var userId = User.GetUserId();
        var user = await db.Users.FindAsync(userId);
        if (user == null)
            return NotFound(new { error = "Пользователь не найден" });

        user.FullName = fullName;
        await db.SaveChangesAsync();
        return Ok(new { id = user.Id, email = user.Email, fullName = user.FullName });
    }

    [HttpPost("change-password")]
    public async Task<IActionResult> ChangePassword(ChangePasswordDto d)
    {
        if (string.IsNullOrEmpty(d.CurrentPassword) || string.IsNullOrEmpty(d.NewPassword))
            return BadRequest(new { error = "Укажите текущий и новый пароль" });
        if (d.NewPassword.Length < 6 || Encoding.UTF8.GetByteCount(d.NewPassword) > 72)
            return BadRequest(new { error = "Новый пароль должен быть не короче 6 символов и не длиннее 72 байт" });

        var userId = User.GetUserId();
        var user = await db.Users.FindAsync(userId);
        if (user == null)
            return NotFound(new { error = "Пользователь не найден" });
        if (!BCrypt.Net.BCrypt.Verify(d.CurrentPassword, user.PasswordHash))
            return BadRequest(new { error = "Неверный текущий пароль" });

        user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(d.NewPassword);
        await db.SaveChangesAsync();
        return Ok(new { message = "Пароль изменён" });
    }

    // ----- Избранное -----

    [HttpGet("favorites")]
    public async Task<IActionResult> Favorites()
    {
        var userId = User.GetUserId();
        var raw = await db.Products
            .Where(p => p.Users.Any(u => u.Id == userId))
            .OrderBy(p => p.Name)
            .Select(p => new
            {
                p.Id,
                p.Sku,
                p.Name,
                p.ImageUrl,
                Category = p.Category.Name,
                Brand = p.Brand.Name,
                Price = p.RetailPrice,
                p.DiscountPercent,
                Available = p.Stocks.Sum(s => s.Quantity - s.Reserved),
                Rating = p.Reviews.Average(r => (double?)r.Rating),
                ReviewsCount = p.Reviews.Count()
            })
            .ToListAsync();

        var items = raw.Select(p => new
        {
            p.Id,
            p.Sku,
            p.Name,
            p.ImageUrl,
            p.Category,
            p.Brand,
            p.Price,
            p.DiscountPercent,
            FinalPrice = Pricing.FinalPrice(p.Price, p.DiscountPercent),
            p.Available,
            p.Rating,
            p.ReviewsCount
        }).ToList();

        return Ok(items);
    }

    [HttpPost("favorites/{productId:int}")]
    public async Task<IActionResult> AddFavorite(int productId)
    {
        var userId = User.GetUserId();
        var product = await db.Products.FindAsync(productId);
        if (product == null)
            return NotFound(new { error = "Товар не найден" });

        var user = await db.Users.Include(u => u.Products).FirstOrDefaultAsync(u => u.Id == userId);
        if (user == null)
            return NotFound(new { error = "Пользователь не найден" });

        if (user.Products.All(p => p.Id != productId))
        {
            user.Products.Add(product);
            await db.SaveChangesAsync();
        }

        return NoContent();
    }

    [HttpDelete("favorites/{productId:int}")]
    public async Task<IActionResult> RemoveFavorite(int productId)
    {
        var userId = User.GetUserId();
        var user = await db.Users.Include(u => u.Products).FirstOrDefaultAsync(u => u.Id == userId);
        if (user == null)
            return NotFound(new { error = "Пользователь не найден" });

        var product = user.Products.FirstOrDefault(p => p.Id == productId);
        if (product != null)
        {
            user.Products.Remove(product);
            await db.SaveChangesAsync();
        }

        return NoContent();
    }

    // ----- Отзывы -----

    [HttpGet("reviews")]
    public async Task<IActionResult> Reviews()
    {
        var userId = User.GetUserId();
        var reviews = await db.Reviews
            .Where(r => r.UserId == userId)
            .OrderByDescending(r => r.CreatedAt)
            .Select(r => new
            {
                r.Id,
                r.ProductId,
                ProductName = r.Product.Name,
                ProductImageUrl = r.Product.ImageUrl,
                r.Rating,
                r.Text,
                r.CreatedAt
            })
            .ToListAsync();

        return Ok(reviews);
    }

    [HttpPost("reviews")]
    public async Task<IActionResult> CreateReview(CreateReviewDto d)
    {
        if (d.Rating < 1 || d.Rating > 5)
            return BadRequest(new { error = "Оценка должна быть от 1 до 5" });

        var text = d.Text?.Trim();
        if (text is { Length: > 2000 })
            return BadRequest(new { error = "Текст отзыва не должен превышать 2000 символов" });

        var userId = User.GetUserId();
        if (!await db.Products.AnyAsync(p => p.Id == d.ProductId))
            return NotFound(new { error = "Товар не найден" });
        if (await db.Reviews.AnyAsync(r => r.UserId == userId && r.ProductId == d.ProductId))
            return Conflict(new { error = "Вы уже оставляли отзыв на этот товар" });

        var review = new Review
        {
            UserId = userId,
            ProductId = d.ProductId,
            Rating = d.Rating,
            Text = string.IsNullOrWhiteSpace(text) ? null : text,
            CreatedAt = DateTime.Now
        };
        db.Reviews.Add(review);
        await db.SaveChangesAsync();

        return Created($"/api/account/reviews/{review.Id}", new
        {
            review.Id,
            review.ProductId,
            review.Rating,
            review.Text,
            review.CreatedAt
        });
    }

    [HttpPut("reviews/{id:int}")]
    public async Task<IActionResult> UpdateReview(int id, UpdateReviewDto d)
    {
        if (d.Rating < 1 || d.Rating > 5)
            return BadRequest(new { error = "Оценка должна быть от 1 до 5" });

        var text = d.Text?.Trim();
        if (text is { Length: > 2000 })
            return BadRequest(new { error = "Текст отзыва не должен превышать 2000 символов" });

        var userId = User.GetUserId();
        var review = await db.Reviews.FirstOrDefaultAsync(r => r.Id == id && r.UserId == userId);
        if (review == null)
            return NotFound(new { error = "Отзыв не найден" });

        review.Rating = d.Rating;
        review.Text = string.IsNullOrWhiteSpace(text) ? null : text;
        await db.SaveChangesAsync();

        return Ok(new
        {
            review.Id,
            review.ProductId,
            review.Rating,
            review.Text,
            review.CreatedAt
        });
    }

    [HttpDelete("reviews/{id:int}")]
    public async Task<IActionResult> DeleteReview(int id)
    {
        var userId = User.GetUserId();
        var review = await db.Reviews.FirstOrDefaultAsync(r => r.Id == id && r.UserId == userId);
        if (review == null)
            return NotFound(new { error = "Отзыв не найден" });

        db.Reviews.Remove(review);
        await db.SaveChangesAsync();
        return NoContent();
    }
}
