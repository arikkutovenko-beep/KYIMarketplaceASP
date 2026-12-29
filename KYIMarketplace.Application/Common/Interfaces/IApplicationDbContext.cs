using KYIMarketplace.Domain.Entities.Catalog;
using KYIMarketplace.Domain.Entities.Content;
using KYIMarketplace.Domain.Entities.Interactions;
using KYIMarketplace.Domain.Entities.Orders;
using KYIMarketplace.Domain.Entities.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace KYIMarketplace.Application.Common.Interfaces;

public interface IApplicationDbContext
{
    DbSet<ApplicationUser> Users { get; }
    DbSet<UserAddress> UserAddresses { get; }
    DbSet<RefreshToken> RefreshTokens { get; }

    DbSet<Category> Categories { get; }
    DbSet<Brand> Brands { get; }
    DbSet<Seller> Sellers { get; }
    DbSet<Product> Products { get; }
    DbSet<ProductVariant> ProductVariants { get; }
    DbSet<ProductImage> ProductImages { get; }
    DbSet<AttributeDefinition> AttributeDefinitions { get; }
    DbSet<ProductAttributeValue> ProductAttributeValues { get; }

    DbSet<Cart> Carts { get; }
    DbSet<CartItem> CartItems { get; }
    DbSet<Order> Orders { get; }
    DbSet<OrderItem> OrderItems { get; }
    DbSet<PromoCode> PromoCodes { get; }

    DbSet<Review> Reviews { get; }
    DbSet<ReviewImage> ReviewImages { get; }
    DbSet<ProductQuestion> ProductQuestions { get; }
    DbSet<QuestionAnswer> QuestionAnswers { get; }
    DbSet<Complaint> Complaints { get; }
    DbSet<WishlistItem> WishlistItems { get; }

    DbSet<Banner> Banners { get; }
    DbSet<CurrencyRate> CurrencyRates { get; }
    DbSet<InfoPage> InfoPages { get; }
    DbSet<FaqItem> FaqItems { get; }
    DbSet<ContactMessage> ContactMessages { get; }
    DbSet<DeliveryTariff> DeliveryTariffs { get; }
    DbSet<OrderStatusHistory> OrderStatusHistory { get; }
    DbSet<ReviewVote> ReviewVotes { get; }
    DbSet<ProductView> ProductViews { get; }
    DbSet<SavedCartItem> SavedCartItems { get; }
    DbSet<NewsletterSubscriber> NewsletterSubscribers { get; }

    /// <summary>Для транзакцій: Database.BeginTransactionAsync().</summary>
    DatabaseFacade Database { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}