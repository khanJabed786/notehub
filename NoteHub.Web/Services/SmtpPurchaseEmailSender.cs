using System.Net;
using System.Net.Mail;

namespace NoteHub.Web.Services;

public sealed class SmtpPurchaseEmailSender(
    IConfiguration configuration,
    ILogger<SmtpPurchaseEmailSender> logger) : IPurchaseEmailSender
{
    private sealed record Settings(
        string Host,
        int Port,
        string FromAddress,
        string FromName,
        string PublicBaseUrl,
        string? UserName,
        string? Password);

    public bool IsConfigured => TryGetSettings() is not null;

    public Task<EmailDeliveryStatus> SendUpiPendingStatusAsync(
        Guid purchaseId,
        string recipientEmail,
        string noteTitle,
        string paymentReference,
        bool isSolutionPurchase,
        CancellationToken cancellationToken)
    {
        var settings = TryGetSettings();
        if (settings is null)
        {
            return Task.FromResult(EmailDeliveryStatus.NotConfigured);
        }

        var statusUrl = new Uri(new Uri(settings.PublicBaseUrl), $"/payment/upi-status/{purchaseId:D}");
        var safeTitle = noteTitle.Replace('\r', ' ').Replace('\n', ' ').Trim();
        var safeReference = paymentReference.Replace('\r', ' ').Replace('\n', ' ').Trim();
        return SendAsync(
            settings,
            purchaseId,
            recipientEmail,
            $"UPI payment received: {safeTitle}",
            $"We received your UPI payment reference {safeReference} for \"{safeTitle}\".\n\nStatus: Awaiting admin verification.\n\nTrack your payment status using this private link:\n{statusUrl}\n\nThe page checks for updates automatically. After approval, it opens your {(isSolutionPurchase ? "solution" : "download")}.",
            cancellationToken);
    }

    public async Task<EmailDeliveryStatus> SendUpiDownloadLinkAsync(
        Guid purchaseId,
        string recipientEmail,
        string noteTitle,
        bool isSolutionPurchase,
        CancellationToken cancellationToken)
    {
        var settings = TryGetSettings();
        if (settings is null)
        {
            return EmailDeliveryStatus.NotConfigured;
        }

        var downloadUrl = new Uri(
            new Uri(settings.PublicBaseUrl),
            isSolutionPurchase
                ? $"/payment/solution-access/{purchaseId:D}"
                : $"/payment/download-access/{purchaseId:D}/file");
        var statusUrl = new Uri(new Uri(settings.PublicBaseUrl), $"/payment/upi-status/{purchaseId:D}");
        var safeTitle = noteTitle.Replace('\r', ' ').Replace('\n', ' ').Trim();
        return await SendAsync(
            settings,
            purchaseId,
            recipientEmail,
            $"Your NoteHub {(isSolutionPurchase ? "solution" : "download")} is ready: {safeTitle}",
            $"Your UPI payment has been verified. Access your {(isSolutionPurchase ? "solution" : "note")} using this link:\n\n{downloadUrl}\n\nTrack the payment status or reopen the access page here:\n{statusUrl}\n\nThis link is valid while your purchase access is active.",
            cancellationToken);
    }

    private async Task<EmailDeliveryStatus> SendAsync(
        Settings settings,
        Guid purchaseId,
        string recipientEmail,
        string subject,
        string body,
        CancellationToken cancellationToken)
    {
        using var message = new MailMessage
        {
            From = new MailAddress(settings.FromAddress, settings.FromName),
            Subject = subject,
            Body = body,
            IsBodyHtml = false
        };
        message.To.Add(new MailAddress(recipientEmail));

        using var client = new SmtpClient(settings.Host, settings.Port)
        {
            EnableSsl = true,
            DeliveryMethod = SmtpDeliveryMethod.Network,
            Timeout = 15000
        };
        if (!string.IsNullOrWhiteSpace(settings.UserName))
        {
            client.Credentials = new NetworkCredential(settings.UserName, settings.Password);
        }

        try
        {
            await client.SendMailAsync(message, cancellationToken);
            return EmailDeliveryStatus.Sent;
        }
        catch (SmtpException exception)
        {
            logger.LogError(exception, "Could not send purchase email for {PurchaseId}", purchaseId);
            return EmailDeliveryStatus.Failed;
        }
    }

    private Settings? TryGetSettings()
    {
        var host = configuration["Email:SmtpHost"]?.Trim();
        var fromAddress = configuration["Email:FromAddress"]?.Trim();
        var fromName = configuration["Email:FromName"]?.Trim();
        var publicBaseUrl = configuration["Site:PublicBaseUrl"]?.Trim();
        var userName = configuration["Email:SmtpUser"]?.Trim();
        var password = configuration["Email:SmtpPassword"];
        var portValue = configuration["Email:SmtpPort"];

        if (string.IsNullOrWhiteSpace(host) ||
            string.IsNullOrWhiteSpace(fromName) ||
            !MailAddress.TryCreate(fromAddress, out _) ||
            !Uri.TryCreate(publicBaseUrl, UriKind.Absolute, out var baseUri) ||
            baseUri.Scheme != Uri.UriSchemeHttps ||
            !int.TryParse(portValue, out var port) ||
            port is < 1 or > 65535 ||
            (string.IsNullOrWhiteSpace(userName) != string.IsNullOrWhiteSpace(password)))
        {
            return null;
        }

        return new Settings(
            host,
            port,
            fromAddress!,
            fromName,
            baseUri.GetLeftPart(UriPartial.Authority),
            string.IsNullOrWhiteSpace(userName) ? null : userName,
            string.IsNullOrWhiteSpace(password) ? null : password);
    }
}
