namespace ToyStore.Api.Infrastructure;

/// <summary>
/// Имена статусов заказа, на которые опирается логика API.
/// Поддерживаются английские варианты (из db/schema.sql) и русские алиасы.
/// </summary>
public static class OrderStatusNames
{
    public static readonly string[] New = { "new", "новый", "новая", "создан", "создана" };

    public static readonly string[] Cancelled =
        { "cancelled", "canceled", "отменен", "отменён", "отменена", "отменено" };

    public static readonly string[] Delivered =
        { "delivered", "доставлен", "доставлено", "выдан", "выдано" };

    public static bool IsNew(string name) => New.Contains(name, StringComparer.OrdinalIgnoreCase);

    public static bool IsCancelled(string name) => Cancelled.Contains(name, StringComparer.OrdinalIgnoreCase);

    public static bool IsDelivered(string name) => Delivered.Contains(name, StringComparer.OrdinalIgnoreCase);
}
