using KYIMarketplace.Domain.Entities.Content;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using static KYIMarketplace.Infrastructure.Persistence.Configurations.ConfigurationConstants;

namespace KYIMarketplace.Infrastructure.Persistence.Configurations;

public class BannerConfiguration : IEntityTypeConfiguration<Banner>
{
    public void Configure(EntityTypeBuilder<Banner> b)
    {
        b.Property(x => x.TitleUk).HasMaxLength(200).IsRequired();
        b.Property(x => x.TitleEn).HasMaxLength(200).IsRequired();
        b.Property(x => x.ImageUrl).HasMaxLength(UrlLength).IsRequired();
        b.Property(x => x.TargetUrl).HasMaxLength(UrlLength);

        b.Property(x => x.SubtitleUk).HasMaxLength(500);
        b.Property(x => x.SubtitleEn).HasMaxLength(500);
        b.Property(x => x.ButtonTextUk).HasMaxLength(100);
        b.Property(x => x.ButtonTextEn).HasMaxLength(100);
        b.Property(x => x.Placement).HasConversion<int>();

        b.HasIndex(x => new { x.IsActive, x.Placement, x.SortOrder });
    }
}

public class InfoPageConfiguration : IEntityTypeConfiguration<InfoPage>
{
    public void Configure(EntityTypeBuilder<InfoPage> b)
    {
        b.Property(p => p.Slug).HasMaxLength(100).IsRequired();
        b.Property(p => p.TitleUk).HasMaxLength(200).IsRequired();
        b.Property(p => p.TitleEn).HasMaxLength(200).IsRequired();
        b.Property(p => p.ContentUk).HasMaxLength(50000);
        b.Property(p => p.ContentEn).HasMaxLength(50000);

        b.HasIndex(p => p.Slug).IsUnique().HasFilter(NotDeleted);
    }
}

public class FaqItemConfiguration : IEntityTypeConfiguration<FaqItem>
{
    public void Configure(EntityTypeBuilder<FaqItem> b)
    {
        b.Property(f => f.QuestionUk).HasMaxLength(500).IsRequired();
        b.Property(f => f.QuestionEn).HasMaxLength(500).IsRequired();
        b.Property(f => f.AnswerUk).HasMaxLength(5000).IsRequired();
        b.Property(f => f.AnswerEn).HasMaxLength(5000).IsRequired();
        b.Property(f => f.Category).HasConversion<int>();

        b.HasIndex(f => new { f.Category, f.SortOrder });
    }
}

public class ContactMessageConfiguration : IEntityTypeConfiguration<ContactMessage>
{
    public void Configure(EntityTypeBuilder<ContactMessage> b)
    {
        b.Property(m => m.Name).HasMaxLength(100).IsRequired();
        b.Property(m => m.Email).HasMaxLength(256).IsRequired();
        b.Property(m => m.OrderNumber).HasMaxLength(32);
        b.Property(m => m.Message).HasMaxLength(5000).IsRequired();
        b.Property(m => m.Reply).HasMaxLength(5000);
        b.Property(m => m.Topic).HasConversion<int>();
        b.Property(m => m.Status).HasConversion<int>();

        b.HasIndex(m => new { m.Status, m.CreatedAt });
        b.HasIndex(m => m.Email);

        b.HasOne(m => m.User).WithMany().HasForeignKey(m => m.UserId).OnDelete(DeleteBehavior.SetNull);
    }
}

public class NewsletterSubscriberConfiguration : IEntityTypeConfiguration<NewsletterSubscriber>
{
    public void Configure(EntityTypeBuilder<NewsletterSubscriber> b)
    {
        b.Property(s => s.Email).HasMaxLength(256).IsRequired();
        b.Property(s => s.UnsubscribeToken).HasMaxLength(64).IsRequired();

        b.HasIndex(s => s.Email).IsUnique().HasFilter(NotDeleted);
        b.HasIndex(s => s.UnsubscribeToken).IsUnique();
    }
}

public class CurrencyRateConfiguration : IEntityTypeConfiguration<CurrencyRate>
{
    public void Configure(EntityTypeBuilder<CurrencyRate> b)
    {
        b.Property(c => c.Code).HasMaxLength(3).IsRequired();
        b.Property(c => c.Symbol).HasMaxLength(8).IsRequired();
        b.Property(c => c.NameUk).HasMaxLength(100).IsRequired();
        b.Property(c => c.NameEn).HasMaxLength(100).IsRequired();
        b.Property(c => c.RateToBase).HasPrecision(18, 6);
        b.ToTable(t => t.HasCheckConstraint("CK_CurrencyRates_Rate", "\"RateToBase\" > 0"));

        b.HasIndex(c => c.Code).IsUnique().HasFilter(NotDeleted);
    }
}
