using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Net;
using Cloudinary = CloudinaryDotNet.Cloudinary;
using CloudinaryAccount = CloudinaryDotNet.Account;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using NoteHub.Infrastructure.Services;
using NoteHub.Web;

namespace NoteHub.Tests;

public class RazorpayAndPolicyTests
{
    [Fact]
    public void UtcTimestampsAreDisplayedInIndiaStandardTime()
    {
        var utc = new DateTime(2026, 12, 2, 14, 30, 0, DateTimeKind.Utc);

        Assert.Equal(new DateTime(2026, 12, 2, 20, 0, 0), IndiaTime.ToIndiaTime(utc));
    }

    [Fact]
    public void CloudinaryPrivateRawDownloadUsesExpiringSignedApiUrl()
    {
        var cloudinary = new Cloudinary(new CloudinaryAccount("test-cloud", "test-key", "test-secret"));
        var url = cloudinary.DownloadPrivate(
            "notehub/notes/example.pdf",
            attachment: false,
            format: null,
            type: "authenticated",
            expiresAt: DateTimeOffset.UtcNow.AddMinutes(2).ToUnixTimeSeconds(),
            resourceType: "raw",
            transformation: null,
            targetFilename: null);
        var uri = new Uri(url);

        Assert.Equal("/v1_1/test-cloud/raw/download", uri.AbsolutePath);
        Assert.Contains("expires_at=", uri.Query);
        Assert.Contains("signature=", uri.Query);
        Assert.Contains("type=authenticated", uri.Query);
    }

    [Fact]
    public void CheckoutSignatureIsVerifiedServerSide()
    {
        var secret = "test-secret";
        var settings = new Dictionary<string, string?>
        {
            ["Razorpay:KeySecret"] = secret
        };
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var factory = new StubHttpClientFactory();
        var service = new RazorpayService(configuration, factory, NullLogger<RazorpayService>.Instance);
        var orderId = "order_test";
        var paymentId = "pay_test";
        var signature = Convert.ToHexString(HMACSHA256.HashData(
            Encoding.UTF8.GetBytes(secret),
            Encoding.UTF8.GetBytes($"{orderId}|{paymentId}"))).ToLowerInvariant();

        Assert.True(service.VerifyCheckoutSignature(orderId, paymentId, signature));
        Assert.False(service.VerifyCheckoutSignature(orderId, "pay_wrong", signature));
    }

    [Fact]
    public void WebhookSignatureIsRejectedWithoutSecret()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection().Build();
        var service = new RazorpayService(configuration, new StubHttpClientFactory(), NullLogger<RazorpayService>.Instance);
        Assert.False(service.VerifyWebhookSignature(Encoding.UTF8.GetBytes("{}"), "invalid"));
    }

    [Fact]
    public async Task RazorpayPaymentLookupReturnsCapturedOrderDetails()
    {
        var settings = new Dictionary<string, string?>
        {
            ["Razorpay:KeyId"] = "test-key",
            ["Razorpay:KeySecret"] = "test-secret"
        };
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var factory = new StubHttpClientFactory(new StubHttpMessageHandler((request, _) =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal("https://api.razorpay.com/v1/payments/pay_test", request.RequestUri?.ToString());
            Assert.NotNull(request.Headers.Authorization);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    """{"status":"captured","order_id":"order_test","amount":1400,"currency":"INR"}""",
                    Encoding.UTF8,
                    "application/json")
            });
        }));

        var result = await new RazorpayService(configuration, factory, NullLogger<RazorpayService>.Instance)
            .GetPaymentAsync("pay_test");

        Assert.True(result.Success);
        Assert.Equal("captured", result.Status);
        Assert.Equal("order_test", result.OrderId);
        Assert.Equal(1400, result.Amount);
        Assert.Equal("INR", result.Currency);
    }

    [Theory]
    [InlineData(12.50, "fixed", 2.25, 2.25)]
    [InlineData(19.99, "percentage", 5, 1.00)]
    [InlineData(10.25, "percentage", 2, 0.21)]
    public void PlatformFeeUsesConfiguredFixedOrPercentageAmount(
        decimal baseAmount,
        string feeType,
        decimal feeValue,
        decimal expected)
    {
        Assert.Equal(expected, PaymentFeeCalculator.Calculate(baseAmount, feeType, feeValue));
    }

    private sealed class StubHttpClientFactory(HttpMessageHandler? handler = null) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler ?? new StubHttpMessageHandler(
            (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound))));
    }

    private sealed class StubHttpMessageHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) => send(request, cancellationToken);
    }
}
