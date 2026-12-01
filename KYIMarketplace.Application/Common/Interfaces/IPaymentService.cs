namespace KYIMarketplace.Application.Common.Interfaces;

public record PaymentCheckoutResult(string PaymentUrl, string TransactionId);

public interface IPaymentService
{
    Task<PaymentCheckoutResult> CreateCheckoutAsync(
        Guid orderId,
        string orderNumber,
        decimal amount,
        string description,
        CancellationToken cancellationToken = default);

    Task<bool> VerifyWebhookAsync(string payload, string signature, CancellationToken cancellationToken = default);
}