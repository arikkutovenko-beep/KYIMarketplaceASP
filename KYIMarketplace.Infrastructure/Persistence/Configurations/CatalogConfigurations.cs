using KYIMarketplace.Domain.Entities.Catalog;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using static KYIMarketplace.Infrastructure.Persistence.Configurations.ConfigurationConstants;

namespace KYIMarketplace.Infrastructure.Persistence.Configurations;

public class CategoryConfiguration : IEntityTypeConfiguration<Category>
{
    public void Configure(EntityTypeBuilder<Category> b)
    {
        b.Property(c => c.NameUk).HasMaxLength(200).IsRequired();
        b.Property(c => c.NameEn).HasMaxLength(200).IsRequired();
        b.Property(c => c.Slug).HasMaxLength(250).IsRequired();
        b.Property(c => c.IconUrl).HasMaxLength(UrlLength);
        b.Property(c => c.ImageUrl).HasMaxLength(UrlLength);

        b.HasIndex(c => c.Slug).IsUnique().HasFilter(NotDeleted);
        b.HasIndex(c => new { c.ParentCategoryId, c.DisplayOrder });

        // категорію з підкатегоріями не можна видалити "каскадом" - лише явно
        b.HasOne(c => c.ParentCategory)
            .WithMany(c => c.SubCategories)
            .HasForeignKey(c => c.ParentCategoryId)
            .OnDelete(DeleteBehavior.Restrict);

        b.HasMany(c => c.Attributes).WithOne(a => a.Category).HasForeignKey(a => a.CategoryId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class BrandConfiguration : IEntityTypeConfiguration<Brand>
{
    public void Configure(EntityTypeBuilder<Brand> b)
    {
        b.Property(x => x.Name).HasMaxLength(150).IsRequired();
        b.Property(x => x.Slug).HasMaxLength(200).IsRequired();
        b.Property(x => x.LogoUrl).HasMaxLength(UrlLength);

        b.HasIndex(x => x.Slug).IsUnique().HasFilter(NotDeleted);
        b.HasIndex(x => x.Name);
    }
}

public class SellerConfiguration : IEntityTypeConfiguration<Seller>
{
    public void Configure(EntityTypeBuilder<Seller> b)
    {
        b.Property(s => s.Name).HasMaxLength(200).IsRequired();
        b.Property(s => s.Description).HasMaxLength(2000);
        b.Property(s => s.LogoUrl).HasMaxLength(UrlLength);
        b.Property(s => s.StatusReason).HasMaxLength(1000);
        b.Property(s => s.Status).HasConversion<int>();

        // один акаунт - один магазин
        b.HasIndex(s => s.UserId).IsUnique().HasFilter("\"UserId\" IS NOT NULL AND \"IsDeleted\" = false");
        b.HasIndex(s => s.Status);

        b.HasOne(s => s.User).WithMany().HasForeignKey(s => s.UserId).OnDelete(DeleteBehavior.SetNull);
    }
}

public class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    public void Configure(EntityTypeBuilder<Product> b)
    {
        b.Property(p => p.NameUk).HasMaxLength(300).IsRequired();
        b.Property(p => p.NameEn).HasMaxLength(300).IsRequired();
        b.Property(p => p.Slug).HasMaxLength(350).IsRequired();
        b.Property(p => p.ShortDescriptionUk).HasMaxLength(200);
        b.Property(p => p.ShortDescriptionEn).HasMaxLength(200);
        b.Property(p => p.DescriptionUk).HasMaxLength(10000);
        b.Property(p => p.DescriptionEn).HasMaxLength(10000);

        b.HasIndex(p => p.Slug).IsUnique().HasFilter(NotDeleted);

        // каталог: фільтр за категорією серед активних + сортування
        b.HasIndex(p => new { p.CategoryId, p.IsActive });
        b.HasIndex(p => p.BrandId);
        b.HasIndex(p => p.SellerId);
        b.HasIndex(p => p.SalesCount);
        b.HasIndex(p => p.CreatedAt);
        b.HasIndex(p => p.AverageRating);

        // довідники не можна видалити, поки на них посилаються товари
        b.HasOne(p => p.Category).WithMany(c => c.Products).HasForeignKey(p => p.CategoryId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(p => p.Brand).WithMany().HasForeignKey(p => p.BrandId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(p => p.Seller).WithMany(s => s.Products).HasForeignKey(p => p.SellerId).OnDelete(DeleteBehavior.Restrict);

        b.HasMany(p => p.Variants).WithOne(v => v.Product).HasForeignKey(v => v.ProductId).OnDelete(DeleteBehavior.Cascade);
        b.HasMany(p => p.AttributeValues).WithOne(a => a.Product).HasForeignKey(a => a.ProductId).OnDelete(DeleteBehavior.Cascade);
        b.HasMany(p => p.Reviews).WithOne(r => r.Product).HasForeignKey(r => r.ProductId).OnDelete(DeleteBehavior.Cascade);
        b.HasMany(p => p.Questions).WithOne(q => q.Product).HasForeignKey(q => q.ProductId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class ProductVariantConfiguration : IEntityTypeConfiguration<ProductVariant>
{
    public void Configure(EntityTypeBuilder<ProductVariant> b)
    {
        b.Property(v => v.Sku).HasMaxLength(64).IsRequired();
        b.Property(v => v.VariantNameUk).HasMaxLength(200);
        b.Property(v => v.VariantNameEn).HasMaxLength(200);
        b.Property(v => v.Price).HasPrecision(MoneyPrecision, MoneyScale);
        b.Property(v => v.OldPrice).HasPrecision(MoneyPrecision, MoneyScale);

        // артикул унікальний (пошук за артикулом - ТЗ 3.4)
        b.HasIndex(v => v.Sku).IsUnique().HasFilter(NotDeleted);
        b.HasIndex(v => new { v.ProductId, v.Price });

        b.HasMany(v => v.Images).WithOne(i => i.ProductVariant).HasForeignKey(i => i.ProductVariantId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class ProductImageConfiguration : IEntityTypeConfiguration<ProductImage>
{
    public void Configure(EntityTypeBuilder<ProductImage> b)
    {
        b.Property(i => i.Url).HasMaxLength(UrlLength).IsRequired();
        b.HasIndex(i => new { i.ProductVariantId, i.SortOrder });
    }
}

public class AttributeDefinitionConfiguration : IEntityTypeConfiguration<AttributeDefinition>
{
    public void Configure(EntityTypeBuilder<AttributeDefinition> b)
    {
        b.Property(a => a.NameUk).HasMaxLength(200).IsRequired();
        b.Property(a => a.NameEn).HasMaxLength(200).IsRequired();
        b.Property(a => a.UnitUk).HasMaxLength(50);
        b.Property(a => a.UnitEn).HasMaxLength(50);
    }
}

public class ProductAttributeValueConfiguration : IEntityTypeConfiguration<ProductAttributeValue>
{
    public void Configure(EntityTypeBuilder<ProductAttributeValue> b)
    {
        b.Property(a => a.ValueUk).HasMaxLength(500).IsRequired();
        b.Property(a => a.ValueEn).HasMaxLength(500).IsRequired();

        // одне значення характеристики на товар
        b.HasIndex(a => new { a.ProductId, a.AttributeDefinitionId }).IsUnique().HasFilter(NotDeleted);
        // фасетні фільтри за характеристиками
        b.HasIndex(a => new { a.AttributeDefinitionId, a.ValueUk });

        b.HasOne(a => a.AttributeDefinition).WithMany().HasForeignKey(a => a.AttributeDefinitionId).OnDelete(DeleteBehavior.Cascade);
    }
}
