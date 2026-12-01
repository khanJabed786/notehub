using System.Globalization;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using NoteHub.Core.Entities;
using NoteHub.Infrastructure.Data;

namespace NoteHub.Infrastructure.Services;

public interface IRazorpayService
{
    Task<(bool Success, string? OrderId, string? Error)> CreateOrderAsync(decimal amount, string currency, string receipt, CancellationToken cancellationToken = default);
    Task<RazorpayPaymentResult> GetPaymentAsync(string paymentId, CancellationToken cancellationToken = default);
    bool VerifyCheckoutSignature(string orderId, string paymentId, string signature);
    bool VerifyWebhookSignature(byte[] body, string? signature);
}

public sealed record RazorpayPaymentResult(
    bool Success,
    string? Status,
    string? OrderId,
    long? Amount,
    string? Currency,
    string? Error);

public sealed class RazorpayService(
    IConfiguration configuration,
    IHttpClientFactory httpClientFactory,
    ILogger<RazorpayService> logger) : IRazorpayService
{
    public async Task<(bool Success, string? OrderId, string? Error)> CreateOrderAsync(decimal amount, string currency, string receipt, CancellationToken cancellationToken = default)
    {
        var keyId = configuration["Razorpay:KeyId"];
        var keySecret = configuration["Razorpay:KeySecret"];
        if (string.IsNullOrWhiteSpace(keyId) || string.IsNullOrWhiteSpace(keySecret))
        {
            return (false, null, "Razorpay is not configured.");
        }
        if (currency != "INR" || amount <= 0)
        {
            return (false, null, "Only positive INR orders are allowed.");
        }

        var paise = decimal.ToInt64(decimal.Round(amount * 100, 0, MidpointRounding.AwayFromZero));
        var payload = JsonSerializer.Serialize(new
        {
            amount = paise,
            currency,
            receipt,
            payment_capture = 1
        });

        var client = httpClientFactory.CreateClient("Razorpay");
        using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.razorpay.com/v1/orders")
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/json")
        };
        var credentials = Convert.ToBase64String(Encoding.ASCII.GetBytes($"{keyId}:{keySecret}"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", credentials);

        using var response = await client.SendAsync(request, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            return (false, null, "Razorpay rejected the order request.");
        }

        using var document = JsonDocument.Parse(body);
        var orderId = document.RootElement.TryGetProperty("id", out var idElement)
            ? idElement.GetString()
            : null;
        return string.IsNullOrWhiteSpace(orderId)
            ? (false, null, "Razorpay did not return an order ID.")
            : (true, orderId, null);
    }

    public async Task<RazorpayPaymentResult> GetPaymentAsync(
        string paymentId,
        CancellationToken cancellationToken = default)
    {
        var keyId = configuration["Razorpay:KeyId"];
        var keySecret = configuration["Razorpay:KeySecret"];
        if (string.IsNullOrWhiteSpace(keyId) || string.IsNullOrWhiteSpace(keySecret))
        {
            return new(false, null, null, null, null, "Razorpay is not configured.");
        }
        if (string.IsNullOrWhiteSpace(paymentId) ||
            paymentId.Length > 100 ||
            paymentId.Any(character => !char.IsAsciiLetterOrDigit(character) && character != '_'))
        {
            return new(false, null, null, null, null, "Invalid Razorpay payment ID.");
        }

        var client = httpClientFactory.CreateClient("Razorpay");
        using var request = new HttpRequestMessage(HttpMethod.Get, $"https://api.razorpay.com/v1/payments/{Uri.EscapeDataString(paymentId)}");
        var credentials = Convert.ToBase64String(Encoding.ASCII.GetBytes($"{keyId}:{keySecret}"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", credentials);
        HttpResponseMessage response;
        try
        {
            response = await client.SendAsync(request, cancellationToken);
        }
        catch (HttpRequestException exception)
        {
            logger.LogWarning(exception, "Could not retrieve payment status from Razorpay.");
            return new(false, null, null, null, null, "Razorpay payment status could not be reached.");
        }
        using (response)
        {
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("Razorpay payment lookup returned HTTP status {StatusCode}.", response.StatusCode);
                return new(false, null, null, null, null, "Razorpay payment status could not be confirmed.");
            }

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
            var root = document.RootElement;
            var status = root.TryGetProperty("status", out var statusElement) ? statusElement.GetString() : null;
            var orderId = root.TryGetProperty("order_id", out var orderElement) ? orderElement.GetString() : null;
            var currency = root.TryGetProperty("currency", out var currencyElement) ? currencyElement.GetString() : null;
            long? amount = root.TryGetProperty("amount", out var amountElement) && amountElement.TryGetInt64(out var minorAmount)
                ? minorAmount
                : null;
            return new(true, status, orderId, amount, currency, null);
        }
    }

    public bool VerifyCheckoutSignature(string orderId, string paymentId, string signature)
    {
        var secret = configuration["Razorpay:KeySecret"];
        if (string.IsNullOrWhiteSpace(secret) || string.IsNullOrWhiteSpace(signature))
        {
            return false;
        }
        var expected = Convert.ToHexString(
            HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes($"{orderId}|{paymentId}"))).ToLowerInvariant();
        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(expected),
            Encoding.UTF8.GetBytes(signature));
    }

    public bool VerifyWebhookSignature(byte[] body, string? signature)
    {
        var secret = configuration["Razorpay:WebhookSecret"];
        if (string.IsNullOrWhiteSpace(secret) || string.IsNullOrWhiteSpace(signature))
        {
            return false;
        }
        var expected = Convert.ToHexString(
            HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), body)).ToLowerInvariant();
        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(expected),
            Encoding.UTF8.GetBytes(signature));
    }
}
