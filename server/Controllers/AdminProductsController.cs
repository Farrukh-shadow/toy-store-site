using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ToyStore.Api.Infrastructure;
using ToyStore.Api.Models;

namespace ToyStore.Api.Controllers;

// Админ-панель товаров. Все методы доступны только роли admin.
[Authorize(Roles = "admin"), ApiController, Route("api/admin")]
public class AdminProductsController(ToyStoreContext db, IWebHostEnvironment env) : ControllerBase
{
    public record AttributeDto(string? Name, string? Value);
    public record StockDto(int WarehouseId, int Quantity, int Reserved = 0);
    public record ProductDto(
        string? Sku, string? Name, string? Description,
        int CategoryId, int BrandId, int? AgeGroupId,
        decimal RetailPrice, decimal PurchasePrice, int DiscountPercent,
        string? ImageUrl, List<string>? Images, List<AttributeDto>? Attributes, List<StockDto>? Stock);

    private static readonly string[] AllowedExt = { ".jpg", ".jpeg", ".png", ".webp", ".gif" };
    private const long MaxImageBytes = 5 * 1024 * 1024;
    private const string UploadUrl = "/images/products/uploads/";

    private string UploadDir =>
        Path.Combine(env.WebRootPath ?? Path.Combine(env.ContentRootPath, "wwwroot"), "images", "products", "uploads");

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    // ---------- список ----------
    // sort: name | sku | price_asc | price_desc | stock_asc | stock_desc | newest
    [HttpGet("products")]
    public async Task<IActionResult> List(string? search, int? categoryId, int? brandId, int? ageGroupId,
        string sort = "name", int page = 1, int pageSize = 20)
    {
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var q = db.Products.AsQueryable();

        if (categoryId != null) q = q.Where(p => p.CategoryId == categoryId);
        if (brandId != null) q = q.Where(p => p.BrandId == brandId);
        if (ageGroupId != null) q = q.Where(p => p.AgeGroupId == ageGroupId);
        q = await ProductSearch.ApplyAsync(q, search);

        q = sort switch
        {
            "sku" => q.OrderBy(p => p.Sku),
            "price_asc" => q.OrderBy(p => p.RetailPrice * (100 - p.DiscountPercent)),
            "price_desc" => q.OrderByDescending(p => p.RetailPrice * (100 - p.DiscountPercent)),
            "stock_asc" => q.OrderBy(p => p.Stocks.Sum(s => s.Quantity)),
            "stock_desc" => q.OrderByDescending(p => p.Stocks.Sum(s => s.Quantity)),
            "newest" => q.OrderByDescending(p => p.Id),
            _ => q.OrderBy(p => p.Name)
        };

        var total = await q.CountAsync();
        var items = await q.Skip((page - 1) * pageSize).Take(pageSize).Select(p => new
        {
            p.Id, p.Sku, p.Name, p.ImageUrl,
            p.CategoryId, Category = p.Category.Name,
            p.BrandId, Brand = p.Brand.Name,
            p.AgeGroupId, AgeGroup = p.AgeGroup == null ? null : p.AgeGroup.Name,
            p.RetailPrice, p.PurchasePrice, p.DiscountPercent,
            FinalPrice = Math.Round(p.RetailPrice * (100 - p.DiscountPercent) / 100m, 2),
            TotalQuantity = p.Stocks.Sum(s => s.Quantity),
            Reserved = p.Stocks.Sum(s => s.Reserved)
        }).ToListAsync();

        return Ok(new { total, page, pageSize, items });
    }

    // ---------- один товар (для формы редактирования) ----------
    [HttpGet("products/{id:int}")]
    public async Task<IActionResult> Get(int id)
    {
        var p = await LoadDetail(id);
        return p == null ? NotFound(new { error = "Товар не найден" }) : Ok(p);
    }

    // ---------- склады (для редактирования остатков) ----------
    [HttpGet("warehouses")]
    public async Task<IActionResult> Warehouses() =>
        Ok(await db.Warehouses.OrderBy(w => w.Name).Select(w => new { w.Id, w.Name, w.Region, w.Address }).ToListAsync());

    // ---------- добавление ----------
    [HttpPost("products")]
    public async Task<IActionResult> Create(ProductDto d)
    {
        var error = await Validate(d, null);
        if (error != null) return BadRequest(new { error });

        var p = new Product();
        Apply(p, d);
        foreach (var image in CleanImageList(d.Images, d.ImageUrl)) p.ProductImages.Add(image);
        if (p.ProductImages.Count > 0) p.ImageUrl = p.ProductImages.OrderBy(i => i.SortOrder).First().ImageUrl;
        foreach (var a in CleanAttributes(d.Attributes)) p.ProductAttributes.Add(a);
        foreach (var s in d.Stock ?? new List<StockDto>())
            p.Stocks.Add(new Stock { WarehouseId = s.WarehouseId, Quantity = s.Quantity, Reserved = s.Reserved });

        db.Products.Add(p);
        await db.SaveChangesAsync();
        return Ok(await LoadDetail(p.Id));
    }

    // ---------- редактирование ----------
    // Attributes и Stock: если поле НЕ передано (null), оно остаётся без изменений;
    // если передано (даже пустым списком), заменяется целиком.
    [HttpPut("products/{id:int}")]
    public async Task<IActionResult> Update(int id, ProductDto d)
    {
        var p = await db.Products
            .Include(x => x.ProductAttributes)
            .Include(x => x.ProductImages)
            .Include(x => x.Stocks)
            .FirstOrDefaultAsync(x => x.Id == id);
        if (p == null) return NotFound(new { error = "Товар не найден" });

        var error = await Validate(d, id);
        if (error != null) return BadRequest(new { error });

        var oldImages = p.ProductImages.Select(i => i.ImageUrl).Append(p.ImageUrl).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct().ToList();
        Apply(p, d);
        if (d.Images != null)
        {
            db.ProductImages.RemoveRange(p.ProductImages.ToList());
            p.ProductImages.Clear();
            foreach (var image in CleanImageList(d.Images, d.ImageUrl)) p.ProductImages.Add(image);
            p.ImageUrl = p.ProductImages.OrderBy(i => i.SortOrder).Select(i => i.ImageUrl).FirstOrDefault();
        }

        if (d.Attributes != null)
        {
            db.ProductAttributes.RemoveRange(p.ProductAttributes.ToList());
            foreach (var a in CleanAttributes(d.Attributes)) p.ProductAttributes.Add(a);
        }

        if (d.Stock != null)
        {
            var ids = d.Stock.Select(x => x.WarehouseId).ToList();
            foreach (var old in p.Stocks.Where(s => !ids.Contains(s.WarehouseId)).ToList())
                db.Stocks.Remove(old);
            foreach (var x in d.Stock)
            {
                var s = p.Stocks.FirstOrDefault(z => z.WarehouseId == x.WarehouseId);
                if (s == null)
                    p.Stocks.Add(new Stock { WarehouseId = x.WarehouseId, Quantity = x.Quantity, Reserved = x.Reserved });
                else
                {
                    s.Quantity = x.Quantity;
                    s.Reserved = x.Reserved;
                }
            }
        }

        await db.SaveChangesAsync();
        foreach (var oldImage in oldImages.Where(x => x != p.ImageUrl && !p.ProductImages.Any(i => i.ImageUrl == x))) await DeleteUploaded(oldImage);
        return Ok(await LoadDetail(id));
    }

    // ---------- удаление ----------
    [HttpDelete("products/{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        var p = await db.Products.FindAsync(id);
        if (p == null) return NotFound(new { error = "Товар не найден" });
        if (await db.OrderItems.AnyAsync(i => i.ProductId == id))
            return Conflict(new { error = "Нельзя удалить товар: он есть в заказах. Обнулите остаток или скройте товар скидкой/ценой." });

        await db.CartItems.Where(c => c.ProductId == id).ExecuteDeleteAsync();   // из корзин убираем
        var images = await db.ProductImages.Where(i => i.ProductId == id).Select(i => i.ImageUrl).ToListAsync();
        images.Add(p.ImageUrl ?? string.Empty);
        db.Products.Remove(p);   // остатки, характеристики, отзывы и избранное удаляются каскадом в БД
        await db.SaveChangesAsync();
        foreach (var image in images.Distinct()) await DeleteUploaded(image);
        return Ok(new { ok = true });
    }

    // ---------- загрузка изображения ----------
    // multipart/form-data, поле "file". Ответ: { "imageUrl": "/images/products/uploads/xxx.jpg" }.
    // Потом этот imageUrl передаётся в POST/PUT товара.
    [HttpPost("products/image")]
    [RequestSizeLimit(6 * 1024 * 1024)]
    public async Task<IActionResult> UploadImage(IFormFile? file)
    {
        if (file == null || file.Length == 0)
            return BadRequest(new { error = "Выберите файл изображения (поле file)" });
        if (file.Length > MaxImageBytes)
            return BadRequest(new { error = "Файл больше 5 МБ" });
        var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (!AllowedExt.Contains(ext) || !(file.ContentType ?? "").StartsWith("image/"))
            return BadRequest(new { error = "Разрешены изображения JPG, PNG, WEBP, GIF" });

        Directory.CreateDirectory(UploadDir);
        var name = Guid.NewGuid().ToString("N") + ext;
        await using (var fs = System.IO.File.Create(Path.Combine(UploadDir, name)))
            await file.CopyToAsync(fs);
        return Ok(new { imageUrl = UploadUrl + name });
    }

    // ---------- вспомогательное ----------
    private async Task<string?> Validate(ProductDto d, int? productId)
    {
        if (string.IsNullOrWhiteSpace(d.Sku)) return "Укажите артикул";
        var sku = d.Sku.Trim().ToUpper();
        if (sku.Length > 20) return "Артикул не длиннее 20 символов";
        if (string.IsNullOrWhiteSpace(d.Name)) return "Укажите название";
        if (d.Name.Trim().Length > 200) return "Название не длиннее 200 символов";
        if (d.RetailPrice < 0 || d.PurchasePrice < 0) return "Цена не может быть отрицательной";
        if (d.RetailPrice > 99999999m || d.PurchasePrice > 99999999m) return "Слишком большая цена";
        if (d.DiscountPercent < 0 || d.DiscountPercent > 100) return "Скидка должна быть от 0 до 100";

        var imageUrls = (d.Images ?? new List<string>()).Append(d.ImageUrl ?? string.Empty)
            .Select(Clean).Where(x => x != null).Distinct().ToList();
        if (imageUrls.Count > 12) return "Можно добавить не более 12 фотографий";
        if (imageUrls.Any(img => !(img!.StartsWith("/") || img.StartsWith("http://") || img.StartsWith("https://"))))
            return "Ссылка на изображение должна начинаться с / или http(s)://";

        if (!await db.Categories.AnyAsync(c => c.Id == d.CategoryId)) return "Категория не найдена";
        if (!await db.Brands.AnyAsync(b => b.Id == d.BrandId)) return "Бренд не найден";
        if (d.AgeGroupId != null && !await db.AgeGroups.AnyAsync(a => a.Id == d.AgeGroupId))
            return "Возрастная группа не найдена";

        var pid = productId ?? 0;
        if (await db.Products.AnyAsync(p => p.Sku == sku && p.Id != pid))
            return "Товар с таким артикулом уже существует";

        if (d.Attributes != null)
        {
            if (d.Attributes.Count > 50) return "Слишком много характеристик (максимум 50)";
            foreach (var a in d.Attributes)
            {
                var n = Clean(a.Name); var v = Clean(a.Value);
                if (n == null && v == null) continue;
                if (n == null || v == null) return "В характеристике нужно заполнить и название, и значение";
                if (n.Length > 80) return "Название характеристики не длиннее 80 символов";
                if (v.Length > 200) return "Значение характеристики не длиннее 200 символов";
            }
        }

        if (d.Stock != null)
        {
            if (d.Stock.Select(s => s.WarehouseId).Distinct().Count() != d.Stock.Count)
                return "Один склад указан несколько раз";
            var whIds = await db.Warehouses.Select(w => w.Id).ToListAsync();
            foreach (var s in d.Stock)
            {
                if (!whIds.Contains(s.WarehouseId)) return $"Склад {s.WarehouseId} не найден";
                if (s.Quantity < 0 || s.Reserved < 0) return "Остаток и резерв не могут быть отрицательными";
                if (s.Reserved > s.Quantity) return "Резерв не может быть больше остатка";
            }
        }
        return null;
    }

    private static void Apply(Product p, ProductDto d)
    {
        p.Sku = d.Sku!.Trim().ToUpper();
        p.Name = d.Name!.Trim();
        p.Description = Clean(d.Description);
        p.ImageUrl = Clean(d.ImageUrl);
        p.CategoryId = d.CategoryId;
        p.BrandId = d.BrandId;
        p.AgeGroupId = d.AgeGroupId;
        p.RetailPrice = d.RetailPrice;
        p.PurchasePrice = d.PurchasePrice;
        p.DiscountPercent = d.DiscountPercent;
    }

    private static List<ProductImage> CleanImageList(List<string>? images, string? fallbackImage)
    {
        var urls = (images ?? new List<string>()).Append(fallbackImage ?? string.Empty)
            .Select(Clean).Where(url => url != null).Distinct().Take(12).ToList();
        return urls.Select((url, index) => new ProductImage { ImageUrl = url!, SortOrder = index }).ToList();
    }

    private static List<ProductAttribute> CleanAttributes(List<AttributeDto>? list)
    {
        var result = new List<ProductAttribute>();
        foreach (var a in list ?? new List<AttributeDto>())
        {
            var n = Clean(a.Name); var v = Clean(a.Value);
            if (n != null && v != null) result.Add(new ProductAttribute { Name = n, Value = v });
        }
        return result;
    }

    private async Task<object?> LoadDetail(int id) =>
        await db.Products.Where(x => x.Id == id).Select(x => new
        {
            x.Id, x.Sku, x.Name, x.Description, x.ImageUrl,
            Images = x.ProductImages.OrderBy(i => i.SortOrder).Select(i => i.ImageUrl),
            x.CategoryId, Category = x.Category.Name,
            x.BrandId, Brand = x.Brand.Name,
            x.AgeGroupId, AgeGroup = x.AgeGroup == null ? null : x.AgeGroup.Name,
            x.RetailPrice, x.PurchasePrice, x.DiscountPercent,
            FinalPrice = Math.Round(x.RetailPrice * (100 - x.DiscountPercent) / 100m, 2),
            Attributes = x.ProductAttributes.OrderBy(a => a.Id).Select(a => new { a.Id, a.Name, a.Value }),
            Stock = x.Stocks.OrderBy(s => s.WarehouseId).Select(s => new
            {
                s.WarehouseId, Warehouse = s.Warehouse.Name, s.Quantity, s.Reserved, Available = s.Quantity - s.Reserved
            })
        }).FirstOrDefaultAsync();

    // Удаляет файл только если он был загружен через админку и больше нигде не используется
    private async Task DeleteUploaded(string? url)
    {
        if (string.IsNullOrEmpty(url) || !url.StartsWith(UploadUrl)) return;
        var name = Path.GetFileName(url);
        if (string.IsNullOrEmpty(name)) return;
        if (await db.Products.AnyAsync(p => p.ImageUrl == url) || await db.ProductImages.AnyAsync(i => i.ImageUrl == url)) return;
        try
        {
            var path = Path.Combine(UploadDir, name);
            if (System.IO.File.Exists(path)) System.IO.File.Delete(path);
        }
        catch (IOException) { }
    }
}
