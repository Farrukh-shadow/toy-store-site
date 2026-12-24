using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ToyStore.Api.Infrastructure;
using ToyStore.Api.Models;

namespace ToyStore.Api.Controllers;

[ApiController, Route("api")]
public class CatalogController(ToyStoreContext db) : ControllerBase
{
    private static readonly string[] StoreCategories =
        ["Мягкие игрушки", "Коллекционные фигурки", "Аксессуары"];

    [HttpGet("categories")]
    public async Task<IActionResult> Categories() =>
        Ok(await db.Categories
            .Where(c => StoreCategories.Contains(c.Name))
            .OrderBy(c => Array.IndexOf(StoreCategories, c.Name))
            .Select(c => new { c.Id, c.Name })
            .ToListAsync());

    [HttpGet("brands")]
    public async Task<IActionResult> Brands() =>
        Ok(await db.Brands.OrderBy(b => b.Name).Select(b => new { b.Id, b.Name }).ToListAsync());

    [HttpGet("age-groups")]
    public async Task<IActionResult> AgeGroups() =>
        Ok(await db.AgeGroups.OrderBy(a => a.Name).Select(a => new { a.Id, a.Name }).ToListAsync());

    // sort: name | price_asc | price_desc | discount
    [HttpGet("products")]
    public async Task<IActionResult> List(string? search, int? categoryId, int? brandId, int? ageGroupId,
        bool inStockOnly = false, string sort = "name", int page = 1, int pageSize = 12)
    {
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, 50);
        var q = db.Products.AsQueryable();

        if (categoryId != null) q = q.Where(p => p.CategoryId == categoryId);
        if (brandId != null) q = q.Where(p => p.BrandId == brandId);
        if (ageGroupId != null) q = q.Where(p => p.AgeGroupId == ageGroupId);
        q = await ProductSearch.ApplyAsync(q, search);
        if (inStockOnly) q = q.Where(p => p.Stocks.Sum(s => s.Quantity - s.Reserved) > 0);

        q = sort switch
        {
            "price_asc" => q.OrderBy(p => p.RetailPrice * (100 - p.DiscountPercent)),
            "price_desc" => q.OrderByDescending(p => p.RetailPrice * (100 - p.DiscountPercent)),
            "discount" => q.OrderByDescending(p => p.DiscountPercent),
            _ => q.OrderBy(p => p.Name)
        };

        var total = await q.CountAsync();
        var items = await q.Skip((page - 1) * pageSize).Take(pageSize).Select(p => new
        {
            p.Id,
            p.Sku,
            p.Name,
            p.ImageUrl,
            Category = p.Category.Name,
            Brand = p.Brand.Name,
            AgeGroup = p.AgeGroup == null ? null : p.AgeGroup.Name,
            Price = p.RetailPrice,
            p.DiscountPercent,
            FinalPrice = Math.Round(p.RetailPrice * (100 - p.DiscountPercent) / 100m, 2),
            Available = p.Stocks.Sum(s => s.Quantity - s.Reserved),
            Rating = p.Reviews.Average(r => (double?)r.Rating),
            ReviewsCount = p.Reviews.Count()
        }).ToListAsync();

        return Ok(new { total, page, pageSize, items });
    }

    [HttpGet("products/{id:int}")]
    public async Task<IActionResult> Get(int id)
    {
        var p = await db.Products.Where(x => x.Id == id).Select(x => new
        {
            x.Id,
            x.Sku,
            x.Name,
            x.Description,
            x.ImageUrl,
            Images = x.ProductImages.OrderBy(i => i.SortOrder).Select(i => i.ImageUrl).ToList(),
            Category = x.Category.Name,
            Brand = x.Brand.Name,
            AgeGroup = x.AgeGroup == null ? null : x.AgeGroup.Name,
            Price = x.RetailPrice,
            x.DiscountPercent,
            FinalPrice = Math.Round(x.RetailPrice * (100 - x.DiscountPercent) / 100m, 2),
            Available = x.Stocks.Sum(s => s.Quantity - s.Reserved),
            Rating = x.Reviews.Average(r => (double?)r.Rating),
            ReviewsCount = x.Reviews.Count(),
            Attributes = x.ProductAttributes.Select(a => new { a.Name, a.Value }),
            Warehouses = x.Stocks.Select(s => new { Warehouse = s.Warehouse.Name, Free = s.Quantity - s.Reserved }),
            Reviews = x.Reviews.OrderByDescending(r => r.CreatedAt)
                .Select(r => new { r.Id, Author = r.User.FullName, r.Rating, r.Text, r.CreatedAt })
        }).FirstOrDefaultAsync();

        return p == null ? NotFound(new { error = "Товар не найден" }) : Ok(p);
    }
}