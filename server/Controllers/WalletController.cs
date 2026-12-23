using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ToyStore.Api.Infrastructure;
using ToyStore.Api.Models;

namespace ToyStore.Api.Controllers;

// Демо-кошелёк: пополнение не связывается с настоящими банками и не переводит реальные деньги.
[ApiController, Route("api/wallet"), Authorize(Roles = "client,admin")]
public class WalletController(ToyStoreContext db) : ControllerBase
{
    private static readonly string[] AllowedProviders =
        ["СберБанк", "Т-Банк", "Альфа-Банк", "ВТБ"];

    public record TopUpDto(decimal Amount, string Provider);

    [HttpGet]
    public async Task<IActionResult> Get()
    {
        var userId = User.GetUserId();
        var user = await db.Users.AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new { u.Id, u.WalletBalance })
            .FirstOrDefaultAsync();

        if (user == null)
            return NotFound(new { error = "Пользователь не найден" });

        var transactions = await db.WalletTransactions.AsNoTracking()
            .Where(t => t.UserId == userId)
            .OrderByDescending(t => t.CreatedAt)
            .ThenByDescending(t => t.Id)
            .Take(20)
            .Select(t => new
            {
                t.Id,
                t.Type,
                t.Amount,
                t.Provider,
                t.Description,
                t.CreatedAt
            })
            .ToListAsync();

        return Ok(new
        {
            balance = user.WalletBalance,
            cardLabel = $"SCP DEMO • {user.Id:D6}",
            isDemo = true,
            transactions
        });
    }

    [HttpPost("top-up")]
    public async Task<IActionResult> TopUp(TopUpDto d)
    {
        if (d.Amount < 100m || d.Amount > 100000m || d.Amount != decimal.Round(d.Amount, 2))
            return BadRequest(new { error = "Сумма демо-пополнения должна быть от 100 до 100 000 ₽, максимум 2 знака после запятой." });

        var provider = AllowedProviders.FirstOrDefault(
            p => string.Equals(p, d.Provider?.Trim(), StringComparison.OrdinalIgnoreCase));
        if (provider == null)
            return BadRequest(new { error = "Выберите банк из списка." });

        var userId = User.GetUserId();
        await using var tx = await db.Database.BeginTransactionAsync();

        // Блокировка строки пользователя защищает баланс от параллельных пополнений и оплат.
        var user = await db.Users
            .FromSqlInterpolated($"SELECT * FROM users WHERE id = {userId} FOR UPDATE")
            .FirstOrDefaultAsync();

        if (user == null)
            return NotFound(new { error = "Пользователь не найден" });

        user.WalletBalance += d.Amount;
        var entry = new WalletTransaction
        {
            UserId = userId,
            Type = "top_up",
            Amount = d.Amount,
            Provider = provider,
            Description = $"Демо-пополнение через {provider}",
            CreatedAt = DateTime.Now
        };
        db.WalletTransactions.Add(entry);

        await db.SaveChangesAsync();
        await tx.CommitAsync();

        return Ok(new
        {
            balance = user.WalletBalance,
            transactionId = entry.Id,
            message = "Демо-баланс пополнен. Реальные деньги не переводились."
        });
    }
}
