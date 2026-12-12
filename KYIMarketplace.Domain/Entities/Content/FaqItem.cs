using KYIMarketplace.Domain.Common;
using KYIMarketplace.Domain.Enums;

namespace KYIMarketplace.Domain.Entities.Content;

/// <summary>Питання-відповідь розділу FAQ.</summary>
public class FaqItem : BaseEntity
{
    public FaqCategory Category { get; set; } = FaqCategory.General;
    public string QuestionUk { get; set; } = string.Empty;
    public string QuestionEn { get; set; } = string.Empty;
    public string AnswerUk { get; set; } = string.Empty;
    public string AnswerEn { get; set; } = string.Empty;
    public int SortOrder { get; set; }
    public bool IsPublished { get; set; } = true;
}
