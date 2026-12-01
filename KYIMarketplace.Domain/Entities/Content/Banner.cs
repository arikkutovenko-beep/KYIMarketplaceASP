using KYIMarketplace.Domain.Common;

namespace KYIMarketplace.Domain.Entities.Content;

public class Banner : BaseEntity
{
    public string TitleUk { get; set; } = string.Empty;
    public string TitleEn { get; set; } = string.Empty;
    public string ImageUrl { get; set; } = string.Empty;
    public string TargetUrl { get; set; } = string.Empty;
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
}