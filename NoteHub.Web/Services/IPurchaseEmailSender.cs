namespace NoteHub.Web.Services;

public enum EmailDeliveryStatus
{
    Sent,
    NotConfigured,
    Failed
}

public interface IPurchaseEmailSender
{
    bool IsConfigured { get; }

    Task<EmailDeliveryStatus> SendUpiPendingStatusAsync(
        Guid purchaseId,
        string recipientEmail,
        string noteTitle,
        string paymentReference,
        bool isSolutionPurchase,
        CancellationToken cancellationToken);

    Task<EmailDeliveryStatus> SendUpiDownloadLinkAsync(
        Guid purchaseId,
        string recipientEmail,
        string noteTitle,
        bool isSolutionPurchase,
        CancellationToken cancellationToken);
}
