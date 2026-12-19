using KYIMarketplace.Domain.Entities.Interactions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using static KYIMarketplace.Infrastructure.Persistence.Configurations.ConfigurationConstants;

namespace KYIMarketplace.Infrastructure.Persistence.Configurations;

public class ReviewConfiguration : IEntityTypeConfiguration<Review>
{
    public void Configure(EntityTypeBuilder<Review> b)
    {
        b.Property(r => r.Comment).HasMaxLength(5000).IsRequired();
        b.Property(r => r.Pros).HasMaxLength(2000);
        b.Property(r => r.Cons).HasMaxLength(2000);
        b.Property(r => r.Status).HasConversion<int>();
        b.Property(r => r.VariantName).HasMaxLength(200);
        b.ToTable(t => t.HasCheckConstraint("CK_Reviews_Rating", "\"Rating\" BETWEEN 1 AND 5"));

        // один відгук користувача на товар
        b.HasIndex(r => new { r.ProductId, r.UserId }).IsUnique().HasFilter(NotDeleted);
        // відгуки на сторінці товару + модерація
        b.HasIndex(r => new { r.ProductId, r.Status, r.CreatedAt });
        b.HasIndex(r => new { r.Status, r.CreatedAt });

        b.HasOne(r => r.User).WithMany().HasForeignKey(r => r.UserId).OnDelete(DeleteBehavior.Cascade);
        b.HasMany(r => r.Images).WithOne(i => i.Review).HasForeignKey(i => i.ReviewId).OnDelete(DeleteBehavior.Cascade);
        b.HasMany(r => r.Votes).WithOne(v => v.Review).HasForeignKey(v => v.ReviewId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class ReviewVoteConfiguration : IEntityTypeConfiguration<ReviewVote>
{
    public void Configure(EntityTypeBuilder<ReviewVote> b)
    {
        // один голос користувача за відгук
        b.HasIndex(v => new { v.ReviewId, v.UserId }).IsUnique().HasFilter(NotDeleted);
        b.HasOne(v => v.User).WithMany().HasForeignKey(v => v.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class ReviewImageConfiguration : IEntityTypeConfiguration<ReviewImage>
{
    public void Configure(EntityTypeBuilder<ReviewImage> b)
    {
        b.Property(i => i.Url).HasMaxLength(UrlLength).IsRequired();
    }
}

public class ProductQuestionConfiguration : IEntityTypeConfiguration<ProductQuestion>
{
    public void Configure(EntityTypeBuilder<ProductQuestion> b)
    {
        b.Property(q => q.QuestionText).HasMaxLength(2000).IsRequired();
        b.Property(q => q.Status).HasConversion<int>();

        b.HasIndex(q => new { q.ProductId, q.Status, q.CreatedAt });
        b.HasIndex(q => new { q.Status, q.CreatedAt });

        b.HasOne(q => q.User).WithMany().HasForeignKey(q => q.UserId).OnDelete(DeleteBehavior.Cascade);
        b.HasMany(q => q.Answers).WithOne(a => a.Question).HasForeignKey(a => a.QuestionId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class QuestionAnswerConfiguration : IEntityTypeConfiguration<QuestionAnswer>
{
    public void Configure(EntityTypeBuilder<QuestionAnswer> b)
    {
        b.Property(a => a.AnswerText).HasMaxLength(2000).IsRequired();
        b.Property(a => a.Status).HasConversion<int>();

        b.HasIndex(a => new { a.QuestionId, a.Status });

        b.HasOne(a => a.User).WithMany().HasForeignKey(a => a.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class ComplaintConfiguration : IEntityTypeConfiguration<Complaint>
{
    public void Configure(EntityTypeBuilder<Complaint> b)
    {
        b.Property(c => c.Reason).HasMaxLength(1000).IsRequired();
        b.Property(c => c.Status).HasConversion<int>();

        b.HasIndex(c => new { c.Status, c.CreatedAt });

        b.HasOne(c => c.User).WithMany().HasForeignKey(c => c.UserId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(c => c.Review).WithMany().HasForeignKey(c => c.ReviewId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(c => c.Question).WithMany().HasForeignKey(c => c.QuestionId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class ProductViewConfiguration : IEntityTypeConfiguration<ProductView>
{
    public void Configure(EntityTypeBuilder<ProductView> b)
    {
        b.HasIndex(v => new { v.UserId, v.ProductId }).IsUnique().HasFilter(NotDeleted);
        b.HasIndex(v => new { v.UserId, v.ViewedAt });

        b.HasOne(v => v.User).WithMany().HasForeignKey(v => v.UserId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(v => v.Product).WithMany().HasForeignKey(v => v.ProductId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class WishlistItemConfiguration : IEntityTypeConfiguration<WishlistItem>
{
    public void Configure(EntityTypeBuilder<WishlistItem> b)
    {
        b.HasIndex(w => new { w.UserId, w.ProductId }).IsUnique().HasFilter(NotDeleted);

        b.HasOne(w => w.User).WithMany().HasForeignKey(w => w.UserId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(w => w.Product).WithMany().HasForeignKey(w => w.ProductId).OnDelete(DeleteBehavior.Cascade);
    }
}
