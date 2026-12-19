using KYIMarketplace.Domain.Common;
using KYIMarketplace.Domain.Enums;

namespace KYIMarketplace.Domain.Entities.Content;

public class Banner : BaseEntity
{
    public string TitleUk { get; set; } = string.Empty;
    public string TitleEn { get; set; } = string.Empty;
    public string? SubtitleUk { get; set; }
    public string? SubtitleEn { get; set; }
    public string? ButtonTextUk { get; set; }
    public string? ButtonTextEn { get; set; }
    public BannerPlacement Placement { get; set; } = BannerPlacement.Hero;
    public string ImageUrl { get; set; } = string.Empty;
    public string TargetUrl { get; set; } = string.Empty;
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
}