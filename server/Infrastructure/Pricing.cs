namespace ToyStore.Api.Infrastructure;

public static class Pricing
{
    /// <summary>Цена за единицу с учётом скидки, округлённая до 2 знаков.</summary>
    public static decimal FinalPrice(decimal retailPrice, int discountPercent) =>
        Math.Round(retailPrice * (100 - discountPercent) / 100m, 2);
}
