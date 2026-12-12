namespace KYIMarketplace.Common;

/// <summary>Розрахунок вартості доставки за тарифами (таблиця DeliveryTariffs, керується адміністратором).</summary>
public static class ShippingCalculator
{
    /// <summary>
    /// Вартість доставки для суми замовлення (після знижки за промокодом).
    /// null - спосіб доставки вимкнено адміністратором. Якщо тарифу немає зовсім - доставка безкоштовна.
    /// </summary>
    public static async Task<ShippingQuoteDto?> QuoteAsync(IApplicationDbContext db, DeliveryMethod method, decimal amount, CancellationToken ct)
    {
        var tariff = await db.DeliveryTariffs.AsNoTracking().FirstOrDefaultAsync(t => t.DeliveryMethod == method, ct);
        if (tariff == null) return new ShippingQuoteDto(method, 0m, null, 0m, null);
        return tariff.IsActive ? Quote(tariff, amount) : null;
    }

    public static ShippingQuoteDto Quote(DeliveryTariff t, decimal amount)
    {
        var free = t.FreeFrom != null && amount >= t.FreeFrom.Value;
        var cost = free ? 0m : t.Price;
        decimal? toFree = t.FreeFrom != null && !free && t.Price > 0 ? t.FreeFrom.Value - amount : null;
        return new ShippingQuoteDto(t.DeliveryMethod, t.Price, t.FreeFrom, cost, toFree);
    }
}

/// <summary>Таймлайн замовлення: кожна зміна статусу записується в OrderStatusHistory.</summary>
public static class OrderTimeline
{
    // Додаємо через DbSet, а не через order.StatusHistory: Id (Guid) задається в конструкторі BaseEntity,
    // тож EF прийняв би новий запис у навігації вже завантаженого замовлення за наявний і зробив би UPDATE.
    public static void Record(IApplicationDbContext db, Order order, OrderStatus status, Guid? userId = null, string? comment = null)
    {
        db.OrderStatusHistory.Add(new OrderStatusHistory
        {
            OrderId = order.Id,
            Status = status,
            ChangedByUserId = userId,
            Comment = string.IsNullOrWhiteSpace(comment) ? null : comment.Trim()
        });
    }

    /// <summary>Змінює статус замовлення та записує зміну в історію (якщо статус дійсно змінився).</summary>
    public static bool SetStatus(IApplicationDbContext db, Order order, OrderStatus status, Guid? userId = null, string? comment = null)
    {
        if (order.Status == status) return false;
        order.Status = status;
        Record(db, order, status, userId, comment);
        return true;
    }
}
