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

    public static string NewsletterWelcome(string unsubscribeLink) =>
        Wrap("Дякуємо за підписку!",
            "<p>Ви отримуватимете новини, знижки та добірки KYI Marketplace.</p>" +
            $"<p><a href=\"{E(unsubscribeLink)}\">Відписатися від розсилки</a></p>");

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
            (o.DiscountAmount > 0 ? $"<p>Знижка: -{o.DiscountAmount:0.00} грн</p>" : "") +
            $"<p>Доставка: {(o.ShippingCost > 0 ? $"{o.ShippingCost:0.00} грн" : "безкоштовно")}</p>" +
            (o.GiftWrap ? $"<p>Подарункове пакування: {o.GiftWrapCost:0.00} грн</p>" : "") +
            (o.CustomerNote != null ? $"<p>Ваш коментар: <i>{E(o.CustomerNote)}</i></p>" : "") +
            $"<p><b>Разом до сплати: {o.TotalAmount:0.00} грн</b></p>" +
            $"<p>Статус: {StatusLabel(o.Status)}</p>");
    }

    public static string SellerStatusChanged(string name, string shopName, SellerStatus status, string? reason, string cabinetLink)
    {
        var (title, text) = status switch
        {
            SellerStatus.Approved => ("Магазин схвалено", $"Ваш магазин <b>{E(shopName)}</b> перевірено та схвалено. Тепер ви можете додавати товари й отримувати замовлення."),
            SellerStatus.Rejected => ("Заявку магазину відхилено", $"На жаль, заявку магазину <b>{E(shopName)}</b> відхилено. Виправте дані профілю магазину - заявку буде розглянуто повторно."),
            SellerStatus.Blocked => ("Магазин заблоковано", $"Магазин <b>{E(shopName)}</b> заблоковано адміністратором. Товари магазину приховано з каталогу."),
            _ => ("Магазин на розгляді", $"Магазин <b>{E(shopName)}</b> очікує перевірки адміністратором.")
        };

        var reasonHtml = string.IsNullOrWhiteSpace(reason) ? "" : $"<p>Коментар адміністратора: <i>{E(reason)}</i></p>";
        return Wrap(title, $"<p>Вітаємо, {E(name)}!</p><p>{text}</p>{reasonHtml}{Button(cabinetLink, "Кабінет продавця")}");
    }

    public static string SellerNewOrder(string shopName, Order o, IEnumerable<OrderItem> items, string cabinetLink)
    {
        var rows = new StringBuilder();
        foreach (var i in items)
        {
            rows.Append($"<tr><td>{E(i.ProductNameSnapshot)}</td><td align=\"center\">{i.Quantity}</td><td align=\"right\">{i.UnitPriceSnapshot * i.Quantity:0.00} грн</td></tr>");
        }

        return Wrap($"Нове замовлення {o.OrderNumber}",
            $"<p>Магазин <b>{E(shopName)}</b> отримав нове замовлення.</p>" +
            $"<table width=\"100%\" cellpadding=\"6\" style=\"border-collapse:collapse\">{rows}</table>" +
            Button(cabinetLink, "Відкрити замовлення"));
    }

    public static string ContactReceived(ContactMessage m) =>
        Wrap("Ми отримали ваше звернення",
            $"<p>Вітаємо, {E(m.Name)}!</p><p>Дякуємо за звернення. Ми відповімо на цю адресу протягом 24 годин.</p>" +
            $"<blockquote style=\"color:#555;border-left:3px solid #ddd;padding-left:12px\">{E(m.Message)}</blockquote>");

    public static string ContactForSupport(ContactMessage m) =>
        Wrap($"Нове звернення: {m.Topic}",
            $"<p><b>{E(m.Name)}</b> &lt;{E(m.Email)}&gt;</p>" +
            (string.IsNullOrWhiteSpace(m.OrderNumber) ? "" : $"<p>Замовлення: {E(m.OrderNumber)}</p>") +
            $"<p>{E(m.Message)}</p>");

    public static string ContactReply(ContactMessage m) =>
        Wrap("Відповідь на ваше звернення",
            $"<p>Вітаємо, {E(m.Name)}!</p><p>{E(m.Reply).Replace("\n", "<br/>")}</p>" +
            $"<p style=\"color:#888\">Ваше звернення:</p><blockquote style=\"color:#555;border-left:3px solid #ddd;padding-left:12px\">{E(m.Message)}</blockquote>");

    public static string OrderStatusChanged(Order o)
    {
        var tracking = string.IsNullOrWhiteSpace(o.TrackingNumber) ? "" : $"<p>ТТН: <b>{E(o.TrackingNumber)}</b></p>";
        return Wrap($"Замовлення {o.OrderNumber}: {StatusLabel(o.Status)}",
            $"<p>Вітаємо, {E(o.CustomerFirstName)}! Статус вашого замовлення змінено на <b>{StatusLabel(o.Status)}</b>.</p>{tracking}");
    }
}
