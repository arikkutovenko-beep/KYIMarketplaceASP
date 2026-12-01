using KYIMarketplace.Application.Common.Interfaces;
using Microsoft.Extensions.Configuration;

namespace KYIMarketplace.Infrastructure.Services;

public class PaymentService : IPaymentService
{
    private readonly IConfiguration _configuration;

    public PaymentService(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    public Task<PaymentCheckoutResult> CreateCheckoutAsync(
        Guid orderId,
        string orderNumber,
        decimal amount,
        string description,
        CancellationToken cancellationToken = default)
    {
        var transactionId = $"tx_{orderId:N}";
        var baseUrl = _configuration["Payment:CheckoutBaseUrl"]?.TrimEnd('/') ?? "https://checkout.local";
        var paymentUrl = $"{baseUrl}/pay?order={orderNumber}&tx={transactionId}&amount={amount:0.00}";

        return Task.FromResult(new PaymentCheckoutResult(paymentUrl, transactionId));
    }

    public Task<bool> VerifyWebhookAsync(string payload, string signature, CancellationToken cancellationToken = default)
    {
        var isValid = !string.IsNullOrWhiteSpace(payload) && !string.IsNullOrWhiteSpace(signature);
        return Task.FromResult(isValid);
    }
}