using KYIMarketplace.Domain.Common;

namespace KYIMarketplace.Domain.Entities.Content;

/// <summary>
/// Інформаційна сторінка (про компанію, доставка й оплата, повернення, контакти, умови, конфіденційність).
/// Текст зберігається в Markdown двома мовами; фронтенд лише відображає його.
/// </summary>
public class InfoPage : BaseEntity
{
    public string Slug { get; set; } = string.Empty;
    public string TitleUk { get; set; } = string.Empty;
    public string TitleEn { get; set; } = string.Empty;
    public string ContentUk { get; set; } = string.Empty;
    public string ContentEn { get; set; } = string.Empty;
    public int SortOrder { get; set; }
    public bool IsPublished { get; set; } = true;
}
