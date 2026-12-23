using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ToyStore.Api.Infrastructure;
using ToyStore.Api.Models;

namespace ToyStore.Api.Controllers;

[ApiController, Route("api/account"), Authorize(Roles = "client,manager,admin")]
public class AccountController(ToyStoreContext db, IWebHostEnvironment env) : ControllerBase
{
    public record UpdateProfileDto(string FullName, string? Address = null, decimal? AddressLatitude = null, decimal? AddressLongitude = null);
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
                u.AvatarUrl,
                u.Address,
                u.AddressLatitude,
                u.AddressLongitude,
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

        var address = d.Address?.Trim();
        if (address is { Length: > 300 })
            return BadRequest(new { error = "Адрес не должен превышать 300 символов" });
        if ((d.AddressLatitude.HasValue && !d.AddressLongitude.HasValue) ||
            (!d.AddressLatitude.HasValue && d.AddressLongitude.HasValue) ||
            (d.AddressLatitude is < -90 or > 90) ||
            (d.AddressLongitude is < -180 or > 180))
            return BadRequest(new { error = "Некорректные координаты адреса" });

        user.FullName = fullName;
        user.Address = string.IsNullOrWhiteSpace(address) ? null : address;
        user.AddressLatitude = d.AddressLatitude;
        user.AddressLongitude = d.AddressLongitude;
        await db.SaveChangesAsync();
        return Ok(new { id = user.Id, email = user.Email, fullName = user.FullName,
            avatarUrl = user.AvatarUrl, address = user.Address,
            addressLatitude = user.AddressLatitude, addressLongitude = user.AddressLongitude });
    }

    [HttpPost("avatar")]
    [RequestSizeLimit(4 * 1024 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = 4 * 1024 * 1024)]
    public async Task<IActionResult> UploadAvatar([FromForm] IFormFile? file)
    {
        if (file == null || file.Length == 0)
            return BadRequest(new { error = "Выберите изображение" });
        if (file.Length > 3 * 1024 * 1024)
            return BadRequest(new { error = "Размер изображения не должен превышать 3 МБ" });

        var extension = file.ContentType.ToLowerInvariant() switch
        {
            "image/jpeg" => ".jpg",
            "image/png" => ".png",
            "image/webp" => ".webp",
            _ => null
        };
        if (extension == null)
            return BadRequest(new { error = "Поддерживаются только JPG, PNG и WebP" });

        // Check the actual file signature too; Content-Type is supplied by the browser.
        var signature = new byte[12];
        int bytesRead;
        await using (var input = file.OpenReadStream())
            bytesRead = await input.ReadAsync(signature.AsMemory(0, signature.Length));

        var validSignature = extension switch
        {
            ".jpg" => bytesRead >= 3 && signature[0] == 0xFF && signature[1] == 0xD8 && signature[2] == 0xFF,
            ".png" => bytesRead >= 8 && signature.Take(8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }),
            ".webp" => bytesRead >= 12 &&
                       System.Text.Encoding.ASCII.GetString(signature, 0, 4) == "RIFF" &&
                       System.Text.Encoding.ASCII.GetString(signature, 8, 4) == "WEBP",
            _ => false
        };
        if (!validSignature)
            return BadRequest(new { error = "Файл не является корректным изображением выбранного формата" });

        var user = await db.Users.FindAsync(User.GetUserId());
        if (user == null)
            return NotFound(new { error = "Пользователь не найден" });

        var webRoot = env.WebRootPath ?? Path.Combine(env.ContentRootPath, "wwwroot");
        var folder = Path.Combine(webRoot, "uploads", "avatars");
        Directory.CreateDirectory(folder);
        var fileName = $"{user.Id}_{Guid.NewGuid():N}{extension}";
        var fullPath = Path.Combine(folder, fileName);
        await using (var stream = System.IO.File.Create(fullPath))
            await file.CopyToAsync(stream);

        var oldUrl = user.AvatarUrl;
        user.AvatarUrl = "/uploads/avatars/" + fileName;
        try
        {
            await db.SaveChangesAsync();
        }
        catch
        {
            if (System.IO.File.Exists(fullPath))
                System.IO.File.Delete(fullPath);
            throw;
        }

        if (!string.IsNullOrWhiteSpace(oldUrl) && oldUrl.StartsWith("/uploads/avatars/", StringComparison.Ordinal))
        {
            var oldPath = Path.Combine(webRoot, oldUrl.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
            try
            {
                if (System.IO.File.Exists(oldPath) && !string.Equals(oldPath, fullPath, StringComparison.Ordinal))
                    System.IO.File.Delete(oldPath);
            }
            catch (IOException) { /* The new avatar is already saved; an old orphan can be cleaned later. */ }
            catch (UnauthorizedAccessException) { /* Keep the successful profile update successful. */ }
        }

        return Ok(new { avatarUrl = user.AvatarUrl });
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

    [Authorize(Roles = "client,admin")]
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

    [Authorize(Roles = "client,admin")]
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

    [Authorize(Roles = "client,admin")]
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

    [Authorize(Roles = "client,admin")]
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

    [Authorize(Roles = "client,admin")]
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

    [Authorize(Roles = "client,admin")]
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

    [Authorize(Roles = "client,admin")]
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
