using Microsoft.EntityFrameworkCore;
using ToyStore.Api.Models;

namespace ToyStore.Api.Infrastructure;

/// <summary>
/// Поиск товаров: регистронезависимый, по названию, артикулу, бренду и категории; несколько слов = все должны найтись.
/// Сравнение выполняется в приложении, поэтому результат не зависит от локали и коллации PostgreSQL
/// (ILIKE и lower() в БД с «C»-локалью не понимают кириллицу).
/// </summary>
public static class ProductSearch
{
    public static async Task<IQueryable<Product>> ApplyAsync(IQueryable<Product> q, string? search)
    {
        var tokens = Tokenize(search);
        if (tokens.Length == 0) return q;

        var rows = await q.Select(p => new
        {
            p.Id,
            p.Name,
            p.Sku,
            Brand = p.Brand.Name,
            Category = p.Category.Name
        }).ToListAsync();

        var ids = rows
            .Where(r => Matches(r.Name + " " + r.Sku + " " + r.Brand + " " + r.Category, tokens))
            .Select(r => r.Id)
            .ToList();

        return q.Where(p => ids.Contains(p.Id));
    }

    public static string[] Tokenize(string? search) =>
        (search ?? "").Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(Normalize).Where(t => t.Length > 0).ToArray();

    public static bool Matches(string text, string[] tokens)
    {
        var t = Normalize(text);
        return tokens.All(token => t.Contains(token, StringComparison.Ordinal));
    }

    // нижний регистр и «ё» = «е»
    public static string Normalize(string s) => s.Trim().ToLowerInvariant().Replace('ё', 'е');
}

/// <summary>Поиск пользователей (админка): по email и имени, без учёта регистра, несколько слов = все должны найтись.</summary>
public static class UserSearch
{
    public static async Task<IQueryable<User>> ApplyAsync(IQueryable<User> q, string? search)
    {
        var tokens = ProductSearch.Tokenize(search);
        if (tokens.Length == 0) return q;

        var rows = await q.Select(u => new { u.Id, u.Email, u.FullName }).ToListAsync();
        var ids = rows
            .Where(r => ProductSearch.Matches(r.Email + " " + r.FullName, tokens))
            .Select(r => r.Id)
            .ToList();

        return q.Where(u => ids.Contains(u.Id));
    }
}
