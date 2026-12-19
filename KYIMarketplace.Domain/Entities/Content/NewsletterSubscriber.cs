using KYIMarketplace.Domain.Common;

namespace KYIMarketplace.Domain.Entities.Content;

/// <summary>Підписник розсилки (поле "Your email" у футері).</summary>
public class NewsletterSubscriber : BaseEntity
{
    public string Email { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
    public DateTime SubscribedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UnsubscribedAt { get; set; }

    /// <summary>Секрет із посилання для відписки в листі.</summary>
    public string UnsubscribeToken { get; set; } = string.Empty;
}
