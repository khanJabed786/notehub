using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Globalization;
using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using NoteHub.Core.Entities;
using NoteHub.Infrastructure.Data;
using NoteHub.Infrastructure.Services;
using NoteHub.Web.Services;

namespace NoteHub.Web.Controllers;

[Route("payment")]
public sealed class PaymentController(
    NoteHubDbContext db,
    IRazorpayService razorpay,
    IConfiguration configuration,
    IMemoryCache cache,
    IPdfStorageService pdfStorage,
    IAuditLogService auditLogs,
    IPurchaseEmailSender emailSender,
    BuyerFileWatermarkService watermarks) : Controller
{
    [HttpPost("download/{noteId:guid}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateNoteOrder(
        Guid noteId,
        string? buyerEmail,
        CancellationToken cancellationToken) =>
        await CreateNoteOrderAsync(noteId, buyerEmail, false, cancellationToken);

    [HttpPost("solution/{noteId:guid}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateSolutionOrder(
        Guid noteId,
        string? buyerEmail,
        CancellationToken cancellationToken) =>
        await CreateNoteOrderAsync(noteId, buyerEmail, true, cancellationToken);

    private async Task<IActionResult> CreateNoteOrderAsync(
        Guid noteId,
        string? buyerEmail,
        bool isSolutionPurchase,
        CancellationToken cancellationToken)
    {
        var note = await db.Notes.AsNoTracking()
            .FirstOrDefaultAsync(x =>
                x.Id == noteId && x.IsPublished &&
                (isSolutionPurchase
                    ? x.IsPreviousYearQuestion && x.SolutionPrice > 0 &&
                      x.Attachments.Any(attachment => attachment.IsSolution)
                    : x.IsDownloadable),
                cancellationToken);
        if (note is null)
        {
            return NotFound();
        }
        var amount = isSolutionPurchase ? note.SolutionPrice : note.DownloadPrice;
        var existingEntitlement = await db.DownloadEntitlements.AsNoTracking()
            .Where(x =>
                x.NoteId == noteId &&
                !x.Purchase.IsSolutionPurchase &&
                x.Purchase.Status == PurchaseStatus.Paid &&
                !x.Revoked &&
                x.ExpiresAtUtc > DateTime.UtcNow)
            .OrderByDescending(x => x.ExpiresAtUtc)
            .Select(x => x.PurchaseId)
            .FirstOrDefaultAsync(cancellationToken);
        if (!isSolutionPurchase && existingEntitlement != Guid.Empty)
        {
            return Redirect($"/payment/download-access/{existingEntitlement}");
        }

        if (!isSolutionPurchase && note.DownloadPrice <= 0)
        {
            if (string.IsNullOrWhiteSpace(note.PrivatePdfPath) ||
                !await pdfStorage.ExistsAsync(note.PrivatePdfPath, cancellationToken))
            {
                return NotFound();
            }

            var anonymousId = Request.Cookies["NH_ANON_SESSION"] ??
                HttpContext.Connection.RemoteIpAddress?.ToString() ?? "anonymous";
            db.DownloadLogs.Add(new DownloadLog
            {
                Id = Guid.NewGuid(),
                NoteId = note.Id,
                AnonymousSessionIdHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(anonymousId))).ToLowerInvariant(),
                IpAddressHash = Convert.ToHexString(SHA256.HashData(
                    Encoding.UTF8.GetBytes(HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown"))).ToLowerInvariant(),
                DownloadedAtUtc = DateTime.UtcNow
            });
            await db.SaveChangesAsync(cancellationToken);
            Response.Headers["Cache-Control"] = "private, no-store";
            return File(
                await pdfStorage.OpenReadAsync(note.PrivatePdfPath, cancellationToken),
                "application/pdf",
                $"{note.Title}.pdf");
        }

        var (upiId, upiQrImagePath, feeType, feeValue) = await LoadPaymentSettingsAsync(cancellationToken);
        upiId = string.IsNullOrWhiteSpace(note.UpiId) ? upiId : note.UpiId;
        upiQrImagePath = string.IsNullOrWhiteSpace(note.UpiQrImagePath) ? upiQrImagePath : note.UpiQrImagePath;
        var method = Request.Form["method"].ToString();
        var fee = PaymentFeeCalculator.Calculate(amount, feeType, feeValue);
        if (string.IsNullOrWhiteSpace(method))
        {
            ViewBag.NoteId = note.Id;
            ViewBag.Title = $"{note.Title}{(isSolutionPurchase ? " — solution" : "")}";
            ViewBag.BaseAmount = amount;
            ViewBag.IsSolutionPurchase = isSolutionPurchase;
            ViewBag.ProductLabel = isSolutionPurchase ? "Solution" : "Question paper / note";
            ViewBag.CheckoutAction = isSolutionPurchase ? "solution" : "download";
            ViewBag.FeeType = feeType;
            ViewBag.FeeValue = feeValue;
            ViewBag.FeeAmount = fee;
            ViewBag.TotalAmount = amount + fee;
            ViewBag.UpiEnabled = !string.IsNullOrWhiteSpace(upiId) || !string.IsNullOrWhiteSpace(upiQrImagePath);
            ViewBag.RazorpayEnabled =
                !string.IsNullOrWhiteSpace(configuration["Razorpay:KeyId"]) &&
                !string.IsNullOrWhiteSpace(configuration["Razorpay:KeySecret"]);
            ViewBag.BuyerEmail = buyerEmail ?? "";
            return View("PaymentOptions");
        }
        if (method == "upi")
        {
            if (string.IsNullOrWhiteSpace(upiId) && string.IsNullOrWhiteSpace(upiQrImagePath))
            {
                TempData["PaymentError"] = "UPI payments are not configured yet.";
                return Redirect($"/notes/{noteId}");
            }
            return ShowUpiCheckout(note, upiId, upiQrImagePath, "", isSolutionPurchase);
        }
        if (method != "razorpay")
        {
            return BadRequest();
        }
        buyerEmail = buyerEmail?.Trim();
        if (buyerEmail is null || buyerEmail.Length > 254 ||
            !new EmailAddressAttribute().IsValid(buyerEmail))
        {
            ModelState.AddModelError(nameof(buyerEmail), "Enter a valid email address. It will be used to watermark your purchased files.");
            ViewBag.NoteId = note.Id;
            ViewBag.Title = $"{note.Title}{(isSolutionPurchase ? " — solution" : "")}";
            ViewBag.BaseAmount = amount;
            ViewBag.IsSolutionPurchase = isSolutionPurchase;
            ViewBag.ProductLabel = isSolutionPurchase ? "Solution" : "Question paper / note";
            ViewBag.CheckoutAction = isSolutionPurchase ? "solution" : "download";
            ViewBag.FeeType = feeType;
            ViewBag.FeeValue = feeValue;
            ViewBag.FeeAmount = fee;
            ViewBag.TotalAmount = amount + fee;
            ViewBag.RazorpayEnabled = true;
            ViewBag.UpiEnabled = !string.IsNullOrWhiteSpace(upiId) || !string.IsNullOrWhiteSpace(upiQrImagePath);
            ViewBag.BuyerEmail = buyerEmail ?? "";
            return View("PaymentOptions");
        }

        var buyerToken = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        var totalAmount = amount + fee;
        var purchase = new Purchase
        {
            Id = Guid.NewGuid(),
            NoteId = noteId,
            Status = PurchaseStatus.Pending,
            Amount = totalAmount,
            BaseAmount = amount,
            PlatformFee = fee,
            IsSolutionPurchase = isSolutionPurchase,
            PaymentMethod = "Razorpay",
            BuyerEmail = buyerEmail,
            Currency = "INR",
            BuyerTokenHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(buyerToken))).ToLowerInvariant(),
            RazorpayOrderId = "",
            CreatedAtUtc = DateTime.UtcNow
        };

        var result = await razorpay.CreateOrderAsync(totalAmount, "INR", purchase.Id.ToString(), cancellationToken);
        if (!result.Success || string.IsNullOrWhiteSpace(result.OrderId))
        {
            TempData["PaymentError"] = result.Error;
            return Redirect($"/notes/{noteId}");
        }
        purchase.RazorpayOrderId = result.OrderId;
        db.Purchases.Add(purchase);
        await db.SaveChangesAsync(cancellationToken);
        cache.Set($"buyer:{purchase.Id}", buyerToken, TimeSpan.FromMinutes(30));

        ViewBag.KeyId = configuration["Razorpay:KeyId"];
        ViewBag.PurchaseId = purchase.Id;
        ViewBag.OrderId = purchase.RazorpayOrderId;
        ViewBag.Amount = purchase.Amount;
        ViewBag.BaseAmount = purchase.BaseAmount;
        ViewBag.PlatformFee = purchase.PlatformFee;
        ViewBag.Description = $"{note.Title}{(isSolutionPurchase ? " solution" : "")}";
        return View("Checkout");
    }

    [HttpPost("upi/submit/{noteId:guid}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SubmitUpiPayment(
        Guid noteId,
        string? paymentReference,
        string? buyerEmail,
        CancellationToken cancellationToken) =>
        await SubmitUpiPaymentAsync(noteId, paymentReference, buyerEmail, false, cancellationToken);

    [HttpPost("solution/upi/submit/{noteId:guid}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SubmitSolutionUpiPayment(
        Guid noteId,
        string? paymentReference,
        string? buyerEmail,
        CancellationToken cancellationToken) =>
        await SubmitUpiPaymentAsync(noteId, paymentReference, buyerEmail, true, cancellationToken);

    private async Task<IActionResult> SubmitUpiPaymentAsync(
        Guid noteId,
        string? paymentReference,
        string? buyerEmail,
        bool isSolutionPurchase,
        CancellationToken cancellationToken)
    {
        var note = await db.Notes.AsNoTracking().FirstOrDefaultAsync(
            x => x.Id == noteId && x.IsPublished &&
                (isSolutionPurchase
                ? x.IsPreviousYearQuestion && x.SolutionPrice > 0 &&
                  x.Attachments.Any(attachment => attachment.IsSolution)
                    : x.IsDownloadable && x.DownloadPrice > 0),
            cancellationToken);
        if (note is null)
        {
            return NotFound();
        }
        var (upiId, upiQrImagePath, _, _) = await LoadPaymentSettingsAsync(cancellationToken);
        upiId = string.IsNullOrWhiteSpace(note.UpiId) ? upiId : note.UpiId;
        upiQrImagePath = string.IsNullOrWhiteSpace(note.UpiQrImagePath) ? upiQrImagePath : note.UpiQrImagePath;
        if (string.IsNullOrWhiteSpace(upiId) && string.IsNullOrWhiteSpace(upiQrImagePath))
        {
            return BadRequest("UPI payments are not configured.");
        }
        var reference = paymentReference?.Trim().ToUpperInvariant() ?? "";
        buyerEmail = buyerEmail?.Trim();
        if (buyerEmail is null || buyerEmail.Length > 254 ||
            !new EmailAddressAttribute().IsValid(buyerEmail))
        {
            ModelState.AddModelError(nameof(buyerEmail), "Enter a valid email address to receive your download link.");
            return ShowUpiCheckout(note, upiId, upiQrImagePath, reference, isSolutionPurchase, buyerEmail ?? "");
        }
        if (reference.Length is < 6 or > 100)
        {
            ModelState.AddModelError(nameof(paymentReference), "Enter a valid UPI transaction reference.");
            return ShowUpiCheckout(note, upiId, upiQrImagePath, reference, isSolutionPurchase, buyerEmail);
        }
        if (await db.Purchases.AnyAsync(x => x.PaymentReference == reference, cancellationToken))
        {
            ModelState.AddModelError(nameof(paymentReference), "This UPI transaction reference has already been submitted.");
            return ShowUpiCheckout(note, upiId, upiQrImagePath, reference, isSolutionPurchase, buyerEmail);
        }

        var id = Guid.NewGuid();
        var buyerToken = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        db.Purchases.Add(new Purchase
        {
            Id = id,
            NoteId = note.Id,
            Status = PurchaseStatus.Pending,
            Amount = isSolutionPurchase ? note.SolutionPrice : note.DownloadPrice,
            BaseAmount = isSolutionPurchase ? note.SolutionPrice : note.DownloadPrice,
            PlatformFee = 0m,
            IsSolutionPurchase = isSolutionPurchase,
            Currency = "INR",
            PaymentMethod = "UPI",
            PaymentReference = reference,
            BuyerEmail = buyerEmail,
            BuyerTokenHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(buyerToken))).ToLowerInvariant(),
            RazorpayOrderId = $"upi_{id:N}",
            CreatedAtUtc = DateTime.UtcNow
        });
        await db.SaveChangesAsync(cancellationToken);
        var pendingEmailResult = await emailSender.SendUpiPendingStatusAsync(
            id,
            buyerEmail,
            $"{note.Title}{(isSolutionPurchase ? " solution" : "")}",
            reference,
            isSolutionPurchase,
            cancellationToken);
        TempData["UpiSubmissionNotice"] = pendingEmailResult switch
        {
            EmailDeliveryStatus.Sent => $"We sent your private payment-tracking link to {buyerEmail}.",
            EmailDeliveryStatus.NotConfigured => "Payment submitted. Save or bookmark this page to track verification; email notifications are not configured yet.",
            EmailDeliveryStatus.Failed => "Payment submitted, but we could not send the tracking email. Save or bookmark this page to track verification.",
            _ => throw new InvalidOperationException($"Unexpected email delivery status: {pendingEmailResult}.")
        };
        TempData["UpiSubmissionEmailSent"] = pendingEmailResult == EmailDeliveryStatus.Sent;
        return RedirectToAction(nameof(UpiStatus), new { purchaseId = id });
    }

    [HttpGet("upi-status/{purchaseId:guid}")]
    public async Task<IActionResult> UpiStatus(Guid purchaseId, CancellationToken cancellationToken)
    {
        var purchase = await db.Purchases.AsNoTracking().Include(x => x.Note)
            .FirstOrDefaultAsync(x => x.Id == purchaseId && x.PaymentMethod == "UPI", cancellationToken);
        if (purchase is null)
        {
            return NotFound();
        }
        if (purchase.Status == PurchaseStatus.Paid)
        {
            return Redirect(PurchaseAccessUrl(purchase));
        }
        ViewData["Title"] = "UPI payment status";
        ViewBag.SubmissionNotice = TempData["UpiSubmissionNotice"];
        ViewBag.SubmissionEmailSent = TempData["UpiSubmissionEmailSent"] as bool? == true;
        return View("UpiStatus", purchase);
    }

    [HttpGet("upi-status/{purchaseId:guid}/check")]
    public async Task<IActionResult> CheckUpiStatus(Guid purchaseId, CancellationToken cancellationToken)
    {
        var status = await db.Purchases.AsNoTracking()
            .Where(x => x.Id == purchaseId && x.PaymentMethod == "UPI")
            .Select(x => new { x.Status, x.IsSolutionPurchase })
            .FirstOrDefaultAsync(cancellationToken);
        if (status is null)
        {
            return NotFound();
        }

        Response.Headers["Cache-Control"] = "no-store";
        return Json(new
        {
            paid = status.Status == PurchaseStatus.Paid,
            rejected = status.Status is PurchaseStatus.Failed or PurchaseStatus.Refunded,
            redirectUrl = status.IsSolutionPurchase
                ? $"/payment/solution-access/{purchaseId}"
                : $"/payment/download-access/{purchaseId}"
        });
    }

    [Authorize(Roles = "Admin")]
    [HttpPost("/Admin/Payments/{purchaseId:guid}/ApproveUpi")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ApproveUpi(Guid purchaseId, CancellationToken cancellationToken)
    {
        var purchase = await db.Purchases.Include(x => x.Note)
            .FirstOrDefaultAsync(x => x.Id == purchaseId, cancellationToken);
        if (purchase is null || purchase.PaymentMethod != "UPI" || !purchase.NoteId.HasValue)
        {
            return NotFound();
        }
        if (purchase.Status != PurchaseStatus.Paid)
        {
            purchase.Status = PurchaseStatus.Paid;
            purchase.PaidAtUtc = DateTime.UtcNow;
            await EnsureEntitlementAsync(purchase, cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
            await auditLogs.WriteAsync("UpiPaymentApproved", User.Identity?.Name, "Purchase", purchase.Id.ToString(),
                purchase.PaymentReference, HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown");
            TempData["StatusMessage"] = await SendUpiEmailAndDescribeAsync(purchase, cancellationToken);
        }
        else
        {
            TempData["StatusMessage"] = "This payment was already approved.";
        }
        return Redirect("/Admin/Payments");
    }

    [Authorize(Roles = "Admin")]
    [HttpPost("/Admin/Payments/{purchaseId:guid}/SaveUpiBuyerEmail")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveUpiBuyerEmail(
        Guid purchaseId,
        string? buyerEmail,
        CancellationToken cancellationToken)
    {
        buyerEmail = buyerEmail?.Trim();
        if (buyerEmail is null || buyerEmail.Length > 254 ||
            !new EmailAddressAttribute().IsValid(buyerEmail))
        {
            TempData["ErrorMessage"] = "Enter a valid buyer email address before saving.";
            return Redirect("/Admin/Payments#upi-review");
        }

        var purchase = await db.Purchases.FirstOrDefaultAsync(
            x => x.Id == purchaseId && x.PaymentMethod == "UPI" && x.Status == PurchaseStatus.Pending,
            cancellationToken);
        if (purchase is null)
        {
            TempData["ErrorMessage"] = "The pending UPI payment was not found. Refresh the payment queue and try again.";
            return Redirect("/Admin/Payments#upi-review");
        }

        purchase.BuyerEmail = buyerEmail;
        await db.SaveChangesAsync(cancellationToken);
        TempData["StatusMessage"] = "Buyer email saved. Approve the payment to send the download link.";
        return Redirect("/Admin/Payments#upi-review");
    }

    [Authorize(Roles = "Admin")]
    [HttpPost("/Admin/Payments/{purchaseId:guid}/ResendUpiEmail")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ResendUpiEmail(Guid purchaseId, CancellationToken cancellationToken)
    {
        var purchase = await db.Purchases.Include(x => x.Note)
            .FirstOrDefaultAsync(x => x.Id == purchaseId, cancellationToken);
        if (purchase is null || purchase.PaymentMethod != "UPI" ||
            purchase.Status != PurchaseStatus.Paid || string.IsNullOrWhiteSpace(purchase.BuyerEmail))
        {
            TempData["ErrorMessage"] = "A verified UPI purchase with a buyer email is required to resend the download link.";
            return Redirect("/Admin/Payments");
        }

        var result = await SendUpiEmailAndDescribeAsync(purchase, cancellationToken);
        if (result.StartsWith("Payment approved, but", StringComparison.Ordinal))
        {
            TempData["ErrorMessage"] = result;
        }
        else
        {
            TempData["StatusMessage"] = result;
        }
        return Redirect("/Admin/Payments");
    }

    [Authorize(Roles = "Admin")]
    [HttpPost("/Admin/Payments/{purchaseId:guid}/RejectUpi")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RejectUpi(Guid purchaseId, CancellationToken cancellationToken)
    {
        var purchase = await db.Purchases.FirstOrDefaultAsync(x => x.Id == purchaseId, cancellationToken);
        if (purchase is null || purchase.PaymentMethod != "UPI" || purchase.Status != PurchaseStatus.Pending)
        {
            return NotFound();
        }
        purchase.Status = PurchaseStatus.Failed;
        await db.SaveChangesAsync(cancellationToken);
        await auditLogs.WriteAsync("UpiPaymentRejected", User.Identity?.Name, "Purchase", purchase.Id.ToString(),
            purchase.PaymentReference, HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown");
        return Redirect("/Admin/Payments");
    }

    [HttpPost("package/{packageId:guid}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreatePackageOrder(
        Guid packageId,
        string? buyerEmail,
        CancellationToken cancellationToken)
    {
        var package = await db.Packages.AsNoTracking()
            .Include(x => x.PackageNotes)
            .ThenInclude(x => x.Note)
            .FirstOrDefaultAsync(x =>
                x.Id == packageId && x.IsActive && x.Branch.IsActive && x.Semester.IsActive &&
                x.PackageNotes.Any(item =>
                    item.Note.IsPublished &&
                    item.Note.Branch.IsActive &&
                    item.Note.Semester.IsActive &&
                    item.Note.Subject.IsActive),
                cancellationToken);
        if (package is null)
        {
            return NotFound();
        }
        buyerEmail = buyerEmail?.Trim();
        if (buyerEmail is null || buyerEmail.Length > 254 ||
            !new EmailAddressAttribute().IsValid(buyerEmail))
        {
            TempData["PaymentError"] = "Enter a valid email address so your purchased files can be watermarked.";
            return Redirect($"/packages/{packageId}");
        }
        var buyerToken = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        var purchase = new Purchase
        {
            Id = Guid.NewGuid(),
            PackageId = packageId,
            Status = PurchaseStatus.Pending,
            Amount = package.DiscountedPrice,
            BaseAmount = package.DiscountedPrice,
            PlatformFee = 0m,
            PaymentMethod = "Razorpay",
            BuyerEmail = buyerEmail,
            Currency = "INR",
            BuyerTokenHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(buyerToken))).ToLowerInvariant(),
            RazorpayOrderId = "",
            CreatedAtUtc = DateTime.UtcNow
        };
        var result = await razorpay.CreateOrderAsync(package.DiscountedPrice, "INR", purchase.Id.ToString(), cancellationToken);
        if (!result.Success || string.IsNullOrWhiteSpace(result.OrderId))
        {
            TempData["PaymentError"] = result.Error;
            return Redirect($"/packages/{packageId}");
        }
        purchase.RazorpayOrderId = result.OrderId;
        db.Purchases.Add(purchase);
        await db.SaveChangesAsync(cancellationToken);
        cache.Set($"buyer:{purchase.Id}", buyerToken, TimeSpan.FromMinutes(30));
        ViewBag.KeyId = configuration["Razorpay:KeyId"];
        ViewBag.PurchaseId = purchase.Id;
        ViewBag.OrderId = purchase.RazorpayOrderId;
        ViewBag.Amount = purchase.Amount;
        ViewBag.Description = package.Title;
        return View("Checkout");
    }

    [HttpPost("verify")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Verify(
        Guid purchaseId,
        string razorpayOrderId,
        string razorpayPaymentId,
        string razorpaySignature,
        CancellationToken cancellationToken)
    {
        if (!razorpay.VerifyCheckoutSignature(razorpayOrderId, razorpayPaymentId, razorpaySignature))
        {
            return BadRequest("Invalid payment signature.");
        }

        var purchase = await db.Purchases.FirstOrDefaultAsync(x => x.Id == purchaseId, cancellationToken);
        if (purchase is null || purchase.RazorpayOrderId != razorpayOrderId)
        {
            return NotFound();
        }
        if (purchase.Status == PurchaseStatus.Paid)
        {
            return Redirect(PurchaseAccessUrl(purchase));
        }

        purchase.RazorpayPaymentId = razorpayPaymentId;
        var payment = await razorpay.GetPaymentAsync(razorpayPaymentId, cancellationToken);
        if (!payment.Success)
        {
            await db.SaveChangesAsync(cancellationToken);
            ViewData["Title"] = "Confirming your payment";
            ViewBag.PurchaseId = purchase.Id;
            ViewBag.PaymentMessage = "Payment was sent to Razorpay, but NoteHub could not confirm it yet. We will check again automatically. Please do not pay again.";
            return View("PaymentPending");
        }

        if (payment.OrderId != purchase.RazorpayOrderId ||
            payment.Amount != ToMinorUnits(purchase.Amount) ||
            payment.Currency != purchase.Currency)
        {
            return BadRequest("Payment details do not match this order.");
        }

        if (payment.Status == "captured")
        {
            await ConfirmRazorpayPurchaseAsync(purchase, razorpayPaymentId, cancellationToken);
            return Redirect(PurchaseAccessUrl(purchase));
        }

        await db.SaveChangesAsync(cancellationToken);
        ViewData["Title"] = "Confirming your payment";
        ViewBag.PurchaseId = purchase.Id;
        ViewBag.PaymentMessage = "Your payment is still processing. NoteHub will check Razorpay and open your download as soon as payment is confirmed. Please do not pay again.";
        return View("PaymentPending");
    }

    [HttpGet("check/{purchaseId:guid}")]
    public async Task<IActionResult> CheckPayment(Guid purchaseId, CancellationToken cancellationToken)
    {
        Response.Headers["Cache-Control"] = "no-store";
        Response.Headers["Pragma"] = "no-cache";
        var purchase = await db.Purchases.FirstOrDefaultAsync(
            x => x.Id == purchaseId && x.PaymentMethod == "Razorpay",
            cancellationToken);
        if (purchase is null)
        {
            return NotFound();
        }

        var redirectUrl = PurchaseAccessUrl(purchase);
        if (purchase.Status == PurchaseStatus.Paid)
        {
            return Json(new { paid = true, redirectUrl });
        }
        if (string.IsNullOrWhiteSpace(purchase.RazorpayPaymentId))
        {
            return Json(new { paid = false, retryAfterSeconds = 3 });
        }

        var pollKey = $"payment-check:{purchase.Id}";
        if (cache.TryGetValue(pollKey, out _))
        {
            return Json(new { paid = false, retryAfterSeconds = 3 });
        }
        cache.Set(pollKey, true, TimeSpan.FromSeconds(3));

        var payment = await razorpay.GetPaymentAsync(purchase.RazorpayPaymentId, cancellationToken);
        if (!payment.Success)
        {
            return Json(new { paid = false, retryAfterSeconds = 3 });
        }
        if (payment.OrderId != purchase.RazorpayOrderId ||
            payment.Amount != ToMinorUnits(purchase.Amount) ||
            payment.Currency != purchase.Currency)
        {
            return StatusCode(StatusCodes.Status409Conflict);
        }
        if (payment.Status != "captured")
        {
            return Json(new { paid = false, retryAfterSeconds = 3 });
        }

        await ConfirmRazorpayPurchaseAsync(purchase, purchase.RazorpayPaymentId, cancellationToken);
        return Json(new { paid = true, redirectUrl });
    }

    [HttpGet("download-access/{purchaseId:guid}")]
    public async Task<IActionResult> DownloadAccessPage(Guid purchaseId, CancellationToken cancellationToken)
    {
        var entitlement = await db.DownloadEntitlements
            .Include(x => x.Note)
                .ThenInclude(x => x.Attachments)
            .Include(x => x.Purchase)
            .FirstOrDefaultAsync(x =>
                x.PurchaseId == purchaseId &&
                !x.Purchase.IsSolutionPurchase &&
                x.Purchase.Status == PurchaseStatus.Paid &&
                !x.Revoked &&
                x.ExpiresAtUtc > DateTime.UtcNow,
                cancellationToken);
        if (entitlement is null)
        {
            return NotFound();
        }
        ViewData["Title"] = "Download access";
        Response.Headers["Cache-Control"] = "private, no-store";
        ViewBag.PurchaseId = purchaseId;
        ViewBag.Note = entitlement.Note;
        ViewBag.ExpiresAt = entitlement.ExpiresAtUtc;
        ViewBag.HasBuyerEmail = !string.IsNullOrWhiteSpace(entitlement.Purchase.BuyerEmail);
        ViewBag.HasSolutionAccess = await db.SolutionEntitlements.AsNoTracking().AnyAsync(x =>
            x.PurchaseId == purchaseId &&
            x.NoteId == entitlement.NoteId &&
            !x.Revoked &&
            x.ExpiresAtUtc > DateTime.UtcNow,
            cancellationToken);
        return View("DownloadAccess");
    }

    [HttpGet("solution-access/{purchaseId:guid}")]
    public async Task<IActionResult> SolutionAccessPage(Guid purchaseId, CancellationToken cancellationToken)
    {
        var entitlement = await db.SolutionEntitlements
            .Include(x => x.Note).ThenInclude(x => x.Attachments)
            .Include(x => x.Purchase)
            .FirstOrDefaultAsync(x =>
                x.PurchaseId == purchaseId &&
                x.Purchase.Status == PurchaseStatus.Paid &&
                !x.Revoked &&
                x.ExpiresAtUtc > DateTime.UtcNow,
                cancellationToken);
        if (entitlement is null)
        {
            return NotFound();
        }
        Response.Headers["Cache-Control"] = "private, no-store";
        ViewData["Title"] = "Solution access";
        ViewBag.PurchaseId = purchaseId;
        ViewBag.Note = entitlement.Note;
        ViewBag.ExpiresAt = entitlement.ExpiresAtUtc;
        ViewBag.HasBuyerEmail = !string.IsNullOrWhiteSpace(entitlement.Purchase.BuyerEmail);
        ViewBag.IsLegacyIncluded = !entitlement.Purchase.IsSolutionPurchase;
        return View("SolutionAccess", entitlement);
    }

    [HttpGet("solution-access/{purchaseId:guid}/files/{attachmentId:guid}")]
    public async Task<IActionResult> DownloadSolutionAttachment(
        Guid purchaseId,
        Guid attachmentId,
        CancellationToken cancellationToken)
    {
        var entitlement = await db.SolutionEntitlements.AsNoTracking()
            .FirstOrDefaultAsync(x =>
                x.PurchaseId == purchaseId &&
                x.Purchase.Status == PurchaseStatus.Paid &&
                !x.Revoked &&
                x.ExpiresAtUtc > DateTime.UtcNow,
                cancellationToken);
        if (entitlement is null)
        {
            return NotFound();
        }
        var attachment = await db.NoteAttachments.AsNoTracking()
            .FirstOrDefaultAsync(x =>
                x.Id == attachmentId &&
                x.NoteId == entitlement.NoteId &&
                x.IsSolution,
                cancellationToken);
        if (attachment is null || !await pdfStorage.ExistsAsync(attachment.StoredPath, cancellationToken))
        {
            return NotFound();
        }
        return await SendAttachmentDownloadAsync(attachment, entitlement.NoteId, purchaseId, cancellationToken);
    }

    [HttpPost("purchase/{purchaseId:guid}/buyer-email")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveBuyerEmail(
        Guid purchaseId,
        string? buyerEmail,
        CancellationToken cancellationToken)
    {
        buyerEmail = buyerEmail?.Trim();
        if (buyerEmail is null || buyerEmail.Length > 254 ||
            !new EmailAddressAttribute().IsValid(buyerEmail))
        {
            TempData["PaymentError"] = "Enter a valid email address before accessing your purchase.";
            var isSolutionPurchase = await db.Purchases.AsNoTracking()
                .Where(x => x.Id == purchaseId && x.Status == PurchaseStatus.Paid)
                .Select(x => (bool?)x.IsSolutionPurchase)
                .FirstOrDefaultAsync(cancellationToken);
            return isSolutionPurchase is null
                ? NotFound()
                : Redirect(isSolutionPurchase.Value
                    ? $"/payment/solution-access/{purchaseId}"
                    : $"/payment/download-access/{purchaseId}");
        }

        var purchase = await db.Purchases.FirstOrDefaultAsync(
            x => x.Id == purchaseId && x.Status == PurchaseStatus.Paid,
            cancellationToken);
        if (purchase is null)
        {
            return NotFound();
        }
        var hasAccess = purchase.NoteId.HasValue
            ? purchase.IsSolutionPurchase
                ? await db.SolutionEntitlements.AnyAsync(x =>
                    x.PurchaseId == purchaseId && !x.Revoked && x.ExpiresAtUtc > DateTime.UtcNow,
                    cancellationToken)
                : await db.DownloadEntitlements.AnyAsync(x =>
                x.PurchaseId == purchaseId && !x.Revoked && x.ExpiresAtUtc > DateTime.UtcNow,
                cancellationToken)
            : await db.PackageEntitlements.AnyAsync(x =>
                x.PurchaseId == purchaseId && x.ExpiresAtUtc > DateTime.UtcNow,
                cancellationToken);
        if (!hasAccess)
        {
            return NotFound();
        }

        purchase.BuyerEmail = buyerEmail;
        await db.SaveChangesAsync(cancellationToken);
        return purchase.NoteId.HasValue
            ? Redirect(PurchaseAccessUrl(purchase))
            : RedirectToAction(nameof(PackageAccessPage), new { purchaseId });
    }

    [HttpGet("download-access/{purchaseId:guid}/file")]
    public async Task<IActionResult> DownloadAccessFile(Guid purchaseId, CancellationToken cancellationToken)
    {
        var entitlement = await db.DownloadEntitlements
            .Include(x => x.Note)
                .ThenInclude(x => x.Attachments)
            .FirstOrDefaultAsync(x =>
                x.PurchaseId == purchaseId &&
                !x.Purchase.IsSolutionPurchase &&
                x.Purchase.Status == PurchaseStatus.Paid &&
                !x.Revoked &&
                x.ExpiresAtUtc > DateTime.UtcNow,
                cancellationToken);
        if (entitlement is null)
        {
            return NotFound();
        }

        var note = entitlement.Note;
        var primaryPdf = note.Attachments.FirstOrDefault(x => x.IsPrimaryPdf);
        if (primaryPdf is not null && await pdfStorage.ExistsAsync(primaryPdf.StoredPath, cancellationToken))
        {
            return await SendAttachmentDownloadAsync(primaryPdf, note.Id, purchaseId, cancellationToken);
        }

        var storedPdfPath = note.PrivatePdfPath;
        if (!string.IsNullOrWhiteSpace(storedPdfPath) &&
            await pdfStorage.ExistsAsync(storedPdfPath, cancellationToken))
        {
            return await SendPdfDownloadAsync(note, storedPdfPath, purchaseId, cancellationToken);
        }

        if (note.Attachments.Count > 0)
        {
            return RedirectToAction(nameof(DownloadAccessPage), new { purchaseId });
        }

        return NotFound();
    }

    [HttpGet("download-access/{purchaseId:guid}/files/{attachmentId:guid}")]
    public async Task<IActionResult> DownloadAccessAttachmentFile(
        Guid purchaseId,
        Guid attachmentId,
        CancellationToken cancellationToken)
    {
        var noteId = await db.DownloadEntitlements.AsNoTracking()
            .Where(x =>
                x.PurchaseId == purchaseId &&
                !x.Purchase.IsSolutionPurchase &&
                x.Purchase.Status == PurchaseStatus.Paid &&
                !x.Revoked &&
                x.ExpiresAtUtc > DateTime.UtcNow)
            .Select(x => (Guid?)x.NoteId)
            .FirstOrDefaultAsync(cancellationToken);
        if (!noteId.HasValue)
        {
            return NotFound();
        }

        var attachment = await db.NoteAttachments.AsNoTracking()
            .FirstOrDefaultAsync(x => x.NoteId == noteId.Value && x.Id == attachmentId, cancellationToken);
        if (attachment is null || !await pdfStorage.ExistsAsync(attachment.StoredPath, cancellationToken))
        {
            return NotFound();
        }
        if (attachment.IsSolution &&
            await db.Notes.AsNoTracking().AnyAsync(x =>
                x.Id == noteId.Value &&
                x.SolutionPrice > 0 &&
                !db.SolutionEntitlements.Any(entitlement =>
                    entitlement.PurchaseId == purchaseId &&
                    entitlement.NoteId == noteId.Value &&
                    !entitlement.Revoked &&
                    entitlement.ExpiresAtUtc > DateTime.UtcNow),
                cancellationToken))
        {
            return Forbid();
        }

        return await SendAttachmentDownloadAsync(attachment, noteId.Value, purchaseId, cancellationToken);
    }

    [HttpGet("package-access/{purchaseId:guid}")]
    public async Task<IActionResult> PackageAccessPage(Guid purchaseId, CancellationToken cancellationToken)
    {
        var entitlement = await db.PackageEntitlements.AsNoTracking()
            .Include(x => x.Purchase)
            .Include(x => x.Package)
                .ThenInclude(x => x.Branch)
            .Include(x => x.Package)
                .ThenInclude(x => x.Semester)
            .Include(x => x.Package)
                .ThenInclude(x => x.PackageNotes)
                    .ThenInclude(x => x.Note)
                        .ThenInclude(x => x.Subject)
            .Include(x => x.Package)
                .ThenInclude(x => x.PackageNotes)
                .ThenInclude(x => x.Note)
                    .ThenInclude(x => x.Attachments)
            .FirstOrDefaultAsync(x =>
                x.PurchaseId == purchaseId &&
                x.ExpiresAtUtc > DateTime.UtcNow &&
                x.Purchase.Status == PurchaseStatus.Paid,
                cancellationToken);
        if (entitlement is null)
        {
            return NotFound();
        }
        ViewBag.SolutionAccessNoteIds = await db.SolutionEntitlements.AsNoTracking()
            .Where(x =>
                x.PurchaseId == purchaseId &&
                !x.Revoked &&
                x.ExpiresAtUtc > DateTime.UtcNow)
            .Select(x => x.NoteId)
            .ToListAsync(cancellationToken);
        ViewBag.HasBuyerEmail = !string.IsNullOrWhiteSpace(entitlement.Purchase.BuyerEmail);
        Response.Headers["Cache-Control"] = "private, no-store";
        ViewData["Title"] = "Package downloads";
        return View("PackageAccess", entitlement);
    }

    [HttpPost("package-download/{purchaseId:guid}/{noteId:guid}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DownloadPackageNote(
        Guid purchaseId,
        Guid noteId,
        CancellationToken cancellationToken)
    {
        var entitlement = await db.PackageEntitlements.AsNoTracking()
            .Include(x => x.Purchase)
            .Include(x => x.Package)
                .ThenInclude(x => x.PackageNotes)
                    .ThenInclude(x => x.Note)
            .FirstOrDefaultAsync(x =>
                x.PurchaseId == purchaseId &&
                x.Purchase.Status == PurchaseStatus.Paid &&
                x.ExpiresAtUtc > DateTime.UtcNow &&
                x.Package.PackageNotes.Any(item => item.NoteId == noteId),
                cancellationToken);
        var note = entitlement?.Package.PackageNotes.FirstOrDefault(x => x.NoteId == noteId)?.Note;
        if (note is null || string.IsNullOrWhiteSpace(note.PrivatePdfPath) ||
            !await pdfStorage.ExistsAsync(note.PrivatePdfPath, cancellationToken))
        {
            return NotFound();
        }

        return await SendPdfDownloadAsync(note, note.PrivatePdfPath, purchaseId, cancellationToken);
    }

    [HttpPost("package-download/{purchaseId:guid}/{noteId:guid}/files/{attachmentId:guid}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DownloadPackageAttachment(
        Guid purchaseId,
        Guid noteId,
        Guid attachmentId,
        CancellationToken cancellationToken)
    {
        var entitled = await db.PackageEntitlements.AsNoTracking()
            .AnyAsync(x =>
                x.PurchaseId == purchaseId &&
                x.Purchase.Status == PurchaseStatus.Paid &&
                x.ExpiresAtUtc > DateTime.UtcNow &&
                x.Package.PackageNotes.Any(item => item.NoteId == noteId),
                cancellationToken);
        if (!entitled)
        {
            return NotFound();
        }

        var attachment = await db.NoteAttachments.AsNoTracking()
            .FirstOrDefaultAsync(x => x.NoteId == noteId && x.Id == attachmentId, cancellationToken);
        if (attachment is null || !await pdfStorage.ExistsAsync(attachment.StoredPath, cancellationToken))
        {
            return NotFound();
        }
        if (attachment.IsSolution &&
            await db.Notes.AsNoTracking().AnyAsync(x =>
                x.Id == noteId &&
                x.SolutionPrice > 0 &&
                !db.SolutionEntitlements.Any(solution =>
                    solution.PurchaseId == purchaseId &&
                    solution.NoteId == noteId &&
                    !solution.Revoked &&
                    solution.ExpiresAtUtc > DateTime.UtcNow),
                cancellationToken))
        {
            return Forbid();
        }
        return await SendAttachmentDownloadAsync(attachment, noteId, purchaseId, cancellationToken);
    }

    [HttpPost("download/{purchaseId:guid}/{noteId:guid}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DownloadAccess(Guid purchaseId, Guid noteId, CancellationToken cancellationToken)
    {
        var entitlement = await db.DownloadEntitlements
            .Include(x => x.Note)
            .FirstOrDefaultAsync(x =>
                x.PurchaseId == purchaseId &&
                !x.Purchase.IsSolutionPurchase &&
                x.NoteId == noteId &&
                x.Purchase.Status == PurchaseStatus.Paid &&
                !x.Revoked &&
                x.ExpiresAtUtc > DateTime.UtcNow,
                cancellationToken);
        if (entitlement is null)
        {
            return NotFound();
        }

        var note = entitlement.Note;
        var storedPdfPath = note.PrivatePdfPath;
        if (string.IsNullOrWhiteSpace(storedPdfPath) ||
            !await pdfStorage.ExistsAsync(storedPdfPath, cancellationToken))
        {
            return NotFound();
        }
        return await SendPdfDownloadAsync(note, storedPdfPath, purchaseId, cancellationToken);
    }

    private async Task<IActionResult> SendPdfDownloadAsync(
        Note note,
        string storedPdfPath,
        Guid purchaseId,
        CancellationToken cancellationToken)
    {
        var buyerEmail = await db.Purchases.AsNoTracking()
            .Where(x => x.Id == purchaseId && x.Status == PurchaseStatus.Paid)
            .Select(x => x.BuyerEmail)
            .FirstOrDefaultAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(buyerEmail))
        {
            return RedirectToAction(nameof(DownloadAccessPage), new { purchaseId });
        }

        var sessionHash = Convert.ToHexString(SHA256.HashData(
            Encoding.UTF8.GetBytes(Request.Cookies["NH_ANON_SESSION"] ?? HttpContext.Connection.RemoteIpAddress?.ToString() ?? "anonymous"))).ToLowerInvariant();
        db.DownloadLogs.Add(new DownloadLog
        {
            Id = Guid.NewGuid(),
            NoteId = note.Id,
            PurchaseId = purchaseId,
            AnonymousSessionIdHash = sessionHash,
            IpAddressHash = Convert.ToHexString(SHA256.HashData(
                Encoding.UTF8.GetBytes(HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown"))).ToLowerInvariant(),
            DownloadedAtUtc = DateTime.UtcNow
        });
        await db.SaveChangesAsync(cancellationToken);
        await using var source = await pdfStorage.OpenReadAsync(storedPdfPath, cancellationToken);
        var watermarked = await watermarks.ApplyAsync(source, $"{note.Title}.pdf", buyerEmail, cancellationToken);
        Response.Headers["Cache-Control"] = "private, no-store";
        return File(new MemoryStream(watermarked.Content), watermarked.ContentType, $"{note.Title}.pdf");
    }

    [HttpPost("download/{purchaseId:guid}/{noteId:guid}/files/{attachmentId:guid}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DownloadAccessAttachment(
        Guid purchaseId,
        Guid noteId,
        Guid attachmentId,
        CancellationToken cancellationToken)
    {
        var entitled = await db.DownloadEntitlements.AsNoTracking()
            .AnyAsync(x =>
                x.PurchaseId == purchaseId &&
                !x.Purchase.IsSolutionPurchase &&
                x.NoteId == noteId &&
                x.Purchase.Status == PurchaseStatus.Paid &&
                !x.Revoked &&
                x.ExpiresAtUtc > DateTime.UtcNow,
                cancellationToken);
        if (!entitled)
        {
            return NotFound();
        }

        var attachment = await db.NoteAttachments.AsNoTracking()
            .FirstOrDefaultAsync(x => x.NoteId == noteId && x.Id == attachmentId, cancellationToken);
        if (attachment is null || !await pdfStorage.ExistsAsync(attachment.StoredPath, cancellationToken))
        {
            return NotFound();
        }
        if (attachment.IsSolution &&
            await db.Notes.AsNoTracking().AnyAsync(x =>
                x.Id == noteId &&
                x.SolutionPrice > 0 &&
                !db.SolutionEntitlements.Any(solution =>
                    solution.PurchaseId == purchaseId &&
                    solution.NoteId == noteId &&
                    !solution.Revoked &&
                    solution.ExpiresAtUtc > DateTime.UtcNow),
                cancellationToken))
        {
            return Forbid();
        }
        return await SendAttachmentDownloadAsync(attachment, noteId, purchaseId, cancellationToken);
    }

    private async Task<IActionResult> SendAttachmentDownloadAsync(
        NoteAttachment attachment,
        Guid noteId,
        Guid purchaseId,
        CancellationToken cancellationToken)
    {
        var buyer = await db.Purchases.AsNoTracking()
            .Where(x => x.Id == purchaseId && x.Status == PurchaseStatus.Paid)
            .Select(x => new { x.BuyerEmail, x.IsSolutionPurchase, x.PackageId })
            .FirstOrDefaultAsync(cancellationToken);
        if (buyer is null)
        {
            return NotFound();
        }
        if (string.IsNullOrWhiteSpace(buyer.BuyerEmail))
        {
            return Redirect(buyer.PackageId.HasValue
                ? $"/payment/package-access/{purchaseId}"
                : buyer.IsSolutionPurchase
                    ? $"/payment/solution-access/{purchaseId}"
                    : $"/payment/download-access/{purchaseId}");
        }

        var anonymousId = Request.Cookies["NH_ANON_SESSION"] ??
            HttpContext.Connection.RemoteIpAddress?.ToString() ?? "anonymous";
        db.DownloadLogs.Add(new DownloadLog
        {
            Id = Guid.NewGuid(),
            NoteId = noteId,
            PurchaseId = purchaseId,
            AnonymousSessionIdHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(anonymousId))).ToLowerInvariant(),
            IpAddressHash = Convert.ToHexString(SHA256.HashData(
                Encoding.UTF8.GetBytes(HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown"))).ToLowerInvariant(),
            DownloadedAtUtc = DateTime.UtcNow
        });
        await db.SaveChangesAsync(cancellationToken);
        await using var source = await pdfStorage.OpenReadAsync(attachment.StoredPath, cancellationToken);
        var watermarked = await watermarks.ApplyAsync(
            source,
            attachment.OriginalFileName,
            buyer.BuyerEmail,
            cancellationToken);
        Response.Headers["Cache-Control"] = "private, no-store";
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return File(new MemoryStream(watermarked.Content), watermarked.ContentType, attachment.OriginalFileName);
    }

    [HttpPost("webhook")]
    [IgnoreAntiforgeryToken]
    public async Task<IActionResult> Webhook(CancellationToken cancellationToken)
    {
        using var reader = new StreamReader(Request.Body);
        var bodyText = await reader.ReadToEndAsync(cancellationToken);
        var body = Encoding.UTF8.GetBytes(bodyText);
        if (!razorpay.VerifyWebhookSignature(body, Request.Headers["X-Razorpay-Signature"].FirstOrDefault()))
        {
            return Unauthorized();
        }

        using var document = JsonDocument.Parse(bodyText);
        var eventId = document.RootElement.TryGetProperty("event", out var eventElement)
            ? eventElement.GetString() ?? ""
            : "";
        var paymentId = "";
        var refundId = "";
        long? refundAmountMinor = null;
        long? paymentAmountMinor = null;
        var paymentCurrency = "";
        var paymentStatus = "";
        var orderId = "";
        if (document.RootElement.TryGetProperty("payload", out var payload) &&
            payload.TryGetProperty("payment", out var payment) &&
            payment.TryGetProperty("entity", out var entity))
        {
            paymentId = entity.TryGetProperty("id", out var pid) ? pid.GetString() ?? "" : "";
            orderId = entity.TryGetProperty("order_id", out var oid) ? oid.GetString() ?? "" : "";
            paymentStatus = entity.TryGetProperty("status", out var statusElement) ? statusElement.GetString() ?? "" : "";
            paymentCurrency = entity.TryGetProperty("currency", out var currencyElement) ? currencyElement.GetString() ?? "" : "";
            if (entity.TryGetProperty("amount", out var paymentAmount) &&
                paymentAmount.TryGetInt64(out var paymentAmountValue))
            {
                paymentAmountMinor = paymentAmountValue;
            }
            if (entity.TryGetProperty("amount_refunded", out var paymentRefundAmount) &&
                paymentRefundAmount.TryGetInt64(out var paymentRefundAmountMinor))
            {
                refundAmountMinor = paymentRefundAmountMinor;
            }
        }
        if (payload.TryGetProperty("refund", out var refund) &&
            refund.TryGetProperty("entity", out var refundEntity))
        {
            refundId = refundEntity.TryGetProperty("id", out var rid) ? rid.GetString() ?? "" : "";
            paymentId = refundEntity.TryGetProperty("payment_id", out var rpid) ? rpid.GetString() ?? "" : paymentId;
            if (refundEntity.TryGetProperty("amount", out var refundAmount) &&
                refundAmount.TryGetInt64(out var amountMinor))
            {
                refundAmountMinor = amountMinor;
            }
        }
        if (string.IsNullOrWhiteSpace(orderId) && string.IsNullOrWhiteSpace(paymentId))
        {
            return Ok();
        }

        var purchase = !string.IsNullOrWhiteSpace(orderId)
            ? await db.Purchases.FirstOrDefaultAsync(x => x.RazorpayOrderId == orderId, cancellationToken)
            : await db.Purchases.FirstOrDefaultAsync(x => x.RazorpayPaymentId == paymentId, cancellationToken);
        if (purchase is null)
        {
            return Ok();
        }
        var payloadHash = Convert.ToHexString(SHA256.HashData(body)).ToLowerInvariant();
        var providerEventId = $"{eventId}:{(string.IsNullOrWhiteSpace(refundId) ? paymentId : refundId)}";
        if (await db.PaymentTransactions.AnyAsync(x => x.ProviderEventId == providerEventId, cancellationToken))
        {
            return Ok();
        }

        db.PaymentTransactions.Add(new PaymentTransaction
        {
            Id = Guid.NewGuid(),
            PurchaseId = purchase.Id,
            ProviderEventId = providerEventId,
            EventType = eventId,
            PayloadHash = payloadHash,
            SignatureValid = true,
            ProcessedAtUtc = DateTime.UtcNow
        });
        if (eventId == "payment.captured" &&
            paymentStatus == "captured" &&
            orderId == purchase.RazorpayOrderId &&
            paymentAmountMinor == ToMinorUnits(purchase.Amount) &&
            paymentCurrency == purchase.Currency)
        {
            purchase.Status = PurchaseStatus.Paid;
            purchase.RazorpayPaymentId = paymentId;
            purchase.PaidAtUtc ??= DateTime.UtcNow;
            await EnsureEntitlementAsync(purchase, cancellationToken);
        }
        else if (eventId == "payment.failed" && purchase.Status == PurchaseStatus.Pending)
        {
            purchase.Status = PurchaseStatus.Failed;
        }
        else if ((eventId is "refund.processed" or "payment.refunded") &&
                 refundAmountMinor.HasValue &&
                 refundAmountMinor.Value >= decimal.ToInt64(decimal.Round(purchase.Amount * 100, 0, MidpointRounding.AwayFromZero)))
        {
            purchase.Status = PurchaseStatus.Refunded;
            var downloadEntitlements = await db.DownloadEntitlements
                .Where(x => x.PurchaseId == purchase.Id && !x.Revoked)
                .ToListAsync(cancellationToken);
            foreach (var entitlement in downloadEntitlements)
            {
                entitlement.Revoked = true;
            }
            var solutionEntitlements = await db.SolutionEntitlements
                .Where(x => x.PurchaseId == purchase.Id && !x.Revoked)
                .ToListAsync(cancellationToken);
            foreach (var entitlement in solutionEntitlements)
            {
                entitlement.Revoked = true;
            }
            var packageEntitlements = await db.PackageEntitlements
                .Where(x => x.PurchaseId == purchase.Id && x.ExpiresAtUtc > DateTime.UtcNow)
                .ToListAsync(cancellationToken);
            foreach (var entitlement in packageEntitlements)
            {
                entitlement.ExpiresAtUtc = DateTime.UtcNow;
            }
        }
        await db.SaveChangesAsync(cancellationToken);
        return Ok();
    }

    private async Task EnsureEntitlementAsync(Purchase purchase, CancellationToken cancellationToken)
    {
        if (purchase.IsSolutionPurchase && purchase.NoteId.HasValue &&
            !await db.SolutionEntitlements.AnyAsync(x => x.PurchaseId == purchase.Id, cancellationToken))
        {
            db.SolutionEntitlements.Add(new SolutionEntitlement
            {
                Id = Guid.NewGuid(),
                PurchaseId = purchase.Id,
                NoteId = purchase.NoteId.Value,
                ExpiresAtUtc = DateTime.UtcNow.AddHours(24),
                CreatedAtUtc = DateTime.UtcNow
            });
        }
        else if (purchase.NoteId.HasValue &&
            !purchase.IsSolutionPurchase &&
            !await db.DownloadEntitlements.AnyAsync(x => x.PurchaseId == purchase.Id, cancellationToken))
        {
            var accessToken = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
            db.DownloadEntitlements.Add(new DownloadEntitlement
            {
                Id = Guid.NewGuid(),
                PurchaseId = purchase.Id,
                NoteId = purchase.NoteId.Value,
                AccessTokenHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(accessToken))).ToLowerInvariant(),
                ExpiresAtUtc = DateTime.UtcNow.AddHours(24),
                CreatedAtUtc = DateTime.UtcNow
            });
            cache.Set($"download:{purchase.Id}:{purchase.NoteId}", accessToken, TimeSpan.FromHours(24));
        }

        else if (purchase.PackageId.HasValue &&
                 !await db.PackageEntitlements.AnyAsync(x => x.PurchaseId == purchase.Id, cancellationToken))
        {
            var accessToken = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
            db.PackageEntitlements.Add(new PackageEntitlement
            {
                Id = Guid.NewGuid(),
                PurchaseId = purchase.Id,
                PackageId = purchase.PackageId.Value,
                AccessTokenHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(accessToken))).ToLowerInvariant(),
                ExpiresAtUtc = DateTime.UtcNow.AddDays(365),
                CreatedAtUtc = DateTime.UtcNow
            });
        }
    }

    private async Task ConfirmRazorpayPurchaseAsync(
        Purchase purchase,
        string paymentId,
        CancellationToken cancellationToken)
    {
        if (purchase.Status == PurchaseStatus.Paid)
        {
            return;
        }
        purchase.RazorpayPaymentId = paymentId;
        purchase.Status = PurchaseStatus.Paid;
        purchase.PaidAtUtc = DateTime.UtcNow;
        await EnsureEntitlementAsync(purchase, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
    }

    private static long ToMinorUnits(decimal amount) =>
        decimal.ToInt64(decimal.Round(amount * 100, 0, MidpointRounding.AwayFromZero));

    private async Task<(string UpiId, string? UpiQrImagePath, string FeeType, decimal FeeValue)> LoadPaymentSettingsAsync(
        CancellationToken cancellationToken)
    {
        var values = await db.SiteSettings.AsNoTracking()
            .Where(x => x.Key.StartsWith("Payment:"))
            .ToDictionaryAsync(x => x.Key, x => x.Value, cancellationToken);
        var feeType = values.GetValueOrDefault("Payment:FeeType") == "percentage" ? "percentage" : "fixed";
        var feeValue = decimal.TryParse(
            values.GetValueOrDefault("Payment:FeeValue"),
            NumberStyles.Number,
            CultureInfo.InvariantCulture,
            out var parsedFee) && parsedFee >= 0
                ? parsedFee
                : 0m;
        if (feeType == "percentage")
        {
            feeValue = Math.Min(feeValue, 100m);
        }
        return (
            values.GetValueOrDefault("Payment:UpiId") ?? "",
            values.GetValueOrDefault("Payment:UpiQrImagePath"),
            feeType,
            feeValue);
    }

    private async Task<string> SendUpiEmailAndDescribeAsync(Purchase purchase, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(purchase.BuyerEmail))
        {
            return "Payment approved. The buyer did not provide an email address; they can download from their payment status page.";
        }

        var result = await emailSender.SendUpiDownloadLinkAsync(
            purchase.Id,
            purchase.BuyerEmail,
            purchase.Note?.Title ?? "your note",
            purchase.IsSolutionPurchase,
            cancellationToken);
        return result switch
        {
            EmailDeliveryStatus.Sent => purchase.IsSolutionPurchase
                ? $"Payment approved and solution access emailed to {purchase.BuyerEmail}."
                : $"Payment approved and download link emailed to {purchase.BuyerEmail}.",
            EmailDeliveryStatus.NotConfigured => "Payment approved. Email delivery is not configured; the buyer can download from their payment status page.",
            EmailDeliveryStatus.Failed => "Payment approved, but the download email could not be sent. Check the server logs and use Resend download email after fixing SMTP.",
            _ => throw new InvalidOperationException($"Unexpected email delivery status: {result}.")
        };
    }

    private IActionResult ShowUpiCheckout(
        Note note,
        string upiId,
        string? upiQrImagePath,
        string paymentReference,
        bool isSolutionPurchase = false,
        string buyerEmail = "")
    {
        ViewBag.NoteId = note.Id;
        ViewBag.Title = $"{note.Title}{(isSolutionPurchase ? " — solution" : "")}";
        ViewBag.Amount = isSolutionPurchase ? note.SolutionPrice : note.DownloadPrice;
        ViewBag.IsSolutionPurchase = isSolutionPurchase;
        ViewBag.ProductLabel = isSolutionPurchase ? "Solution" : "Question paper / note";
        ViewBag.UpiSubmitAction = isSolutionPurchase
            ? "solution/upi/submit"
            : "upi/submit";
        ViewBag.UpiId = upiId;
        ViewBag.UpiQrImagePath = upiQrImagePath;
        ViewBag.PaymentReference = paymentReference;
        ViewBag.BuyerEmail = buyerEmail;
        ViewBag.UpiLink = string.IsNullOrWhiteSpace(upiId)
            ? null
            : $"upi://pay?pa={Uri.EscapeDataString(upiId)}&pn=NoteHub&am={((isSolutionPurchase ? note.SolutionPrice : note.DownloadPrice).ToString("0.00", CultureInfo.InvariantCulture))}&cu=INR&tn={Uri.EscapeDataString(ViewBag.Title)}";
        return View("UpiCheckout");
    }

    private static string PurchaseAccessUrl(Purchase purchase) =>
        purchase.PackageId.HasValue
            ? $"/payment/package-access/{purchase.Id}"
            : purchase.IsSolutionPurchase
                ? $"/payment/solution-access/{purchase.Id}"
                : $"/payment/download-access/{purchase.Id}";

}
