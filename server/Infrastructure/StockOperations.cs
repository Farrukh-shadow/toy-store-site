using Microsoft.EntityFrameworkCore;
using ToyStore.Api.Models;

namespace ToyStore.Api.Infrastructure;

/// <summary>Операции с остатками для заказов. Доступно = Quantity - Reserved.</summary>
public static class StockOperations
{
    /// <summary>Снимает резерв (заказ отменён или удалён).</summary>
    public static async Task ReleaseReservedAsync(ToyStoreContext db, IEnumerable<OrderItem> items)
    {
        foreach (var item in items)
        {
            var need = item.Quantity;
            var stocks = await db.Stocks
                .Where(s => s.ProductId == item.ProductId && s.Reserved > 0)
                .OrderByDescending(s => s.Reserved)
                .ToListAsync();
            foreach (var s in stocks)
            {
                if (need <= 0) break;
                var take = Math.Min(s.Reserved, need);
                s.Reserved -= take;
                need -= take;
            }
        }
    }

    /// <summary>Заказ выдан: товар уходит со склада, уменьшаются и остаток, и резерв.</summary>
    public static async Task FinalizeDeliveredAsync(ToyStoreContext db, IEnumerable<OrderItem> items)
    {
        foreach (var item in items)
        {
            var need = item.Quantity;
            var stocks = await db.Stocks
                .Where(s => s.ProductId == item.ProductId && s.Quantity > 0)
                .OrderByDescending(s => s.Reserved)
                .ToListAsync();

            foreach (var s in stocks)   // сначала то, что было в резерве под этот заказ
            {
                if (need <= 0) break;
                var take = Math.Min(Math.Min(s.Reserved, s.Quantity), need);
                s.Quantity -= take;
                s.Reserved -= take;
                need -= take;
            }
            foreach (var s in stocks)   // если резерва не хватило (правили вручную), берём из свободного остатка
            {
                if (need <= 0) break;
                var take = Math.Min(s.Quantity, need);
                s.Quantity -= take;
                need -= take;
            }
        }
    }
}
