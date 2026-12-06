using System.Net;
using System.Text;

namespace KYIMarketplace.Common;

public static class EmailTemplates
{
    private static string E(string? s) => WebUtility.HtmlEncode(s ?? string.Empty);

    private static string Wrap(string title, string body) =>
        "<div style=\"font-family:Arial,sans-serif;max-width:600px;margin:0 auto;padding:24px\">" +
        $"<h2 style=\"color:#00a046\">{E(title)}</h2>{body}" +
        "<hr/><p style=\"color:#888;font-size:12px\">KYI Marketplace</p></div>";

    private static string Button(string link, string text) =>
        $"<p><a href=\"{E(link)}\" style=\"background:#00a046;color:#fff;padding:12px 24px;border-radius:6px;text-decoration:none;display:inline-block\">{E(text)}</a></p>";

    public static string StatusLabel(OrderStatus s) => s switch
    {
        OrderStatus.New => "Нове",
        OrderStatus.Confirmed => "Підтверджено",
        OrderStatus.Paid => "Оплачено",
        OrderStatus.Shipped => "Відправлено",
        OrderStatus.Delivered => "Доставлено",
        OrderStatus.Cancelled => "Скасовано",
        OrderStatus.Returned => "Повернено",
        _ => s.ToString()
    };

    public static string ConfirmEmail(string name, string link) =>
        Wrap("Підтвердження пошти",
            $"<p>Вітаємо, {E(name)}!</p><p>Підтвердіть електронну адресу, щоб завершити реєстрацію:</p>{Button(link, "Підтвердити пошту")}" +
            "<p style=\"color:#888\">Посилання діє 48 годин.</p>");

    public static string ResetPassword(string name, string link) =>
        Wrap("Скидання пароля",
            $"<p>Вітаємо, {E(name)}!</p><p>Щоб встановити новий пароль, натисніть кнопку:</p>{Button(link, "Скинути пароль")}" +
            "<p style=\"color:#888\">Посилання діє 1 годину. Якщо це були не ви - просто проігноруйте лист.</p>");

    public static string OrderCreated(Order o)
    {
        var rows = new StringBuilder();
        foreach (var i in o.Items)
        {
            rows.Append($"<tr><td>{E(i.ProductNameSnapshot)}</td><td align=\"center\">{i.Quantity}</td><td align=\"right\">{i.UnitPriceSnapshot * i.Quantity:0.00} грн</td></tr>");
        }

        return Wrap($"Замовлення {o.OrderNumber} прийнято",
            $"<p>Дякуємо, {E(o.CustomerFirstName)}! Ми отримали ваше замовлення.</p>" +
            $"<table width=\"100%\" cellpadding=\"6\" style=\"border-collapse:collapse\">{rows}</table>" +
            $"<p><b>Разом до сплати: {o.TotalAmount:0.00} грн</b></p>" +
            $"<p>Статус: {StatusLabel(o.Status)}</p>");
    }

    public static string OrderStatusChanged(Order o)
    {
        var tracking = string.IsNullOrWhiteSpace(o.TrackingNumber) ? "" : $"<p>ТТН: <b>{E(o.TrackingNumber)}</b></p>";
        return Wrap($"Замовлення {o.OrderNumber}: {StatusLabel(o.Status)}",
            $"<p>Вітаємо, {E(o.CustomerFirstName)}! Статус вашого замовлення змінено на <b>{StatusLabel(o.Status)}</b>.</p>{tracking}");
    }
}
