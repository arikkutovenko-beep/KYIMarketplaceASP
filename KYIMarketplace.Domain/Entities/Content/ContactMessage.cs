using KYIMarketplace.Domain.Common;
using KYIMarketplace.Domain.Entities.Users;
using KYIMarketplace.Domain.Enums;

namespace KYIMarketplace.Domain.Entities.Content;

/// <summary>Звернення з форми "Напишіть нам" (сторінка контактів). Обробляється в адмінці.</summary>
public class ContactMessage : BaseEntity
{
    public string Name { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string? OrderNumber { get; set; }
    public ContactTopic Topic { get; set; } = ContactTopic.Other;
    public string Message { get; set; } = string.Empty;

    /// <summary>Автор, якщо звернення надіслав авторизований користувач.</summary>
    public Guid? UserId { get; set; }
    public ApplicationUser? User { get; set; }

    public ContactMessageStatus Status { get; set; } = ContactMessageStatus.New;
    /// <summary>Відповідь адміністратора (надсилається на email автора).</summary>
    public string? Reply { get; set; }
    public DateTime? RepliedAt { get; set; }
}
