using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using System.Text.RegularExpressions;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using NoteHub.Core.Entities;
using NoteHub.Infrastructure.Data;
using NoteHub.Infrastructure.Services;
using NoteHub.Web.ViewModels;
using NoteHub.Web.Services;

namespace NoteHub.Web.Controllers;

[Route("Admin")]
public sealed class AdminController(
    UserManager<IdentityUser> userManager,
    SignInManager<IdentityUser> signInManager,
    RoleManager<IdentityRole> roleManager,
    NoteHubDbContext db,
    IAuditLogService auditLogs,
    IPdfStorageService pdfStorage,
    IWebHostEnvironment environment,
    IConfiguration configuration,
    IPurchaseEmailSender emailSender) : Controller
{
    private static readonly HashSet<string> AdPlacements =
    [
        "Homepage banner",
        "Notes listing",
        "Branch page",
        "Subject page",
        "PDF reader sidebar",
        "Below reader",
        "Footer"
    ];

    [Authorize(Roles = "Admin")]
    [HttpGet("")]
    [HttpGet("Dashboard")]
    public async Task<IActionResult> Dashboard(CancellationToken cancellationToken)
    {
        ViewBag.TotalNotes = await db.Notes.CountAsync(cancellationToken);
        ViewBag.PublishedNotes = await db.Notes.CountAsync(x => x.IsPublished, cancellationToken);
        ViewBag.PendingUpiPayments = await db.Purchases.CountAsync(
            x => x.PaymentMethod == "UPI" && x.Status == PurchaseStatus.Pending, cancellationToken);
        ViewBag.PendingSubmissions = await db.AnonymousSubmissions.CountAsync(x => x.Status == SubmissionStatus.Pending, cancellationToken);
        ViewBag.RejectedSubmissions = await db.AnonymousSubmissions.CountAsync(x => x.Status == SubmissionStatus.Rejected, cancellationToken);
        ViewBag.TotalPurchases = await db.Purchases.CountAsync(x => x.Status == PurchaseStatus.Paid, cancellationToken);
        ViewBag.TotalRevenue = await db.Purchases.Where(x => x.Status == PurchaseStatus.Paid).SumAsync(x => (decimal?)x.Amount, cancellationToken) ?? 0m;
        ViewBag.ReadingSessions = await db.ReadingSessions.CountAsync(cancellationToken);
        ViewBag.TotalVisitors = await db.VisitorVisits.Select(x => x.VisitorIdHash).Distinct().CountAsync(cancellationToken);
        ViewBag.Downloads = await db.DownloadLogs.CountAsync(cancellationToken);
        ViewBag.RecentAuditLogs = await db.AuditLogs
            .AsNoTracking()
            .OrderByDescending(x => x.CreatedAtUtc)
            .Take(8)
            .ToListAsync(cancellationToken);
        var privateStorageUsage = await db.NoteAttachments.AsNoTracking()
            .Where(x => x.StoredPath.StartsWith("cloudinary:") || x.StoredPath.StartsWith("r2:"))
            .GroupBy(x => x.UploadedByUserId)
            .Select(group => new
            {
                UploaderId = group.Key,
                FileCount = group.Count(),
                SizeBytes = group.Sum(x => x.SizeBytes)
            })
            .OrderByDescending(x => x.SizeBytes)
            .ToListAsync(cancellationToken);
        var uploaderIds = privateStorageUsage.Where(x => x.UploaderId != null)
            .Select(x => x.UploaderId!)
            .Distinct()
            .ToList();
        var uploaderNames = await userManager.Users
            .Where(x => uploaderIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.Email ?? x.UserName ?? "Admin", cancellationToken);
        var storageRows = privateStorageUsage.Select(x => new AdminStorageUsageRow(
            x.UploaderId is null
                ? "Legacy / unknown uploader"
                : uploaderNames.GetValueOrDefault(x.UploaderId, "Deleted or unknown admin"),
            x.FileCount,
            x.SizeBytes)).ToList();
        var legacyPrivateNotes = db.Notes.AsNoTracking()
            .Where(x => x.PrivatePdfPath != null &&
                (x.PrivatePdfPath.StartsWith("cloudinary:") || x.PrivatePdfPath.StartsWith("r2:")) &&
                !db.NoteAttachments.Any(attachment => attachment.StoredPath == x.PrivatePdfPath));
        var legacyFileCount = await legacyPrivateNotes.CountAsync(cancellationToken);
        if (legacyFileCount > 0)
        {
            var legacySizeBytes = await legacyPrivateNotes.SumAsync(x => x.PdfSizeBytes, cancellationToken);
            storageRows.Add(new AdminStorageUsageRow("Legacy / unknown uploader", legacyFileCount, legacySizeBytes));
        }
        ViewBag.PrivateStorageRows = storageRows;
        ViewBag.PrivateStorageTotalBytes = storageRows.Sum(x => x.SizeBytes);
        ViewBag.PrivateStorageFileCount = storageRows.Sum(x => x.FileCount);
        ViewBag.CloudinaryConfigured = pdfStorage.IsCloudinaryConfigured;
        ViewBag.CloudinaryUploadEnabled = await pdfStorage.IsAdminCloudinaryUploadEnabledAsync(cancellationToken);
        ViewData["Title"] = "Dashboard";
        return View();
    }

    [Authorize(Roles = "Admin")]
    [HttpPost("Storage/Cloudinary")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveCloudinaryStorageSettings(bool enabled, CancellationToken cancellationToken)
    {
        if (enabled && !pdfStorage.IsCloudinaryConfigured)
        {
            TempData["ErrorMessage"] =
                "Cloudinary uploads cannot be enabled until Cloudinary credentials are configured.";
            return RedirectToAction(nameof(Dashboard));
        }

        await SetSiteSettingAsync(
            PdfStorageService.AdminCloudinaryUploadsEnabledSettingKey,
            enabled.ToString().ToLowerInvariant(),
            cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        await auditLogs.WriteAsync(
            enabled ? "CloudinaryAdminUploadsEnabled" : "CloudinaryAdminUploadsDisabled",
            User.Identity?.Name,
            "StorageProvider",
            "Cloudinary",
            "Existing private files remain available; this setting controls new admin uploads.",
            HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            userManager.GetUserId(User));
        TempData["StatusMessage"] = enabled
            ? "Cloudinary admin uploads enabled."
            : "Cloudinary admin uploads paused. Existing files remain available.";
        return RedirectToAction(nameof(Dashboard));
    }

    [AllowAnonymous]
    [HttpGet("Login")]
    public IActionResult Login(string? returnUrl = null)
    {
        return View(new AdminLoginViewModel { ReturnUrl = returnUrl });
    }

    [AllowAnonymous]
    [HttpPost("Login")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("admin-login")]
    public async Task<IActionResult> Login(AdminLoginViewModel model)
    {
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var user = await userManager.FindByEmailAsync(model.Email);
        if (user is null)
        {
            ModelState.AddModelError("", "Invalid email or password.");
            return View(model);
        }

        var result = await signInManager.PasswordSignInAsync(
            user,
            model.Password,
            model.RememberMe,
            lockoutOnFailure: true);

        await auditLogs.WriteAsync(
            result.Succeeded ? "AdminLoginSucceeded" : "AdminLoginFailed",
            model.Email,
            "AdminUser",
            user.Id,
            result.IsLockedOut ? "Account locked" : null,
            HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            user.Id);

        if (result.Succeeded)
        {
            if (!string.IsNullOrWhiteSpace(model.ReturnUrl) && Url.IsLocalUrl(model.ReturnUrl))
            {
                return Redirect(model.ReturnUrl);
            }
            return RedirectToAction(nameof(Dashboard));
        }

        if (result.IsLockedOut)
        {
            ModelState.AddModelError("", "The account is temporarily locked.");
        }
        else
        {
            ModelState.AddModelError("", "Invalid email or password.");
        }
        return View(model);
    }

    [Authorize(Roles = "Admin")]
    [HttpPost("Logout")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        var actor = User.Identity?.Name;
        var identityUserId = userManager.GetUserId(User);
        await auditLogs.WriteAsync(
            "AdminLogout",
            actor,
            "AdminUser",
            identityUserId,
            null,
            HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            identityUserId);
        await signInManager.SignOutAsync();
        return RedirectToAction(nameof(Login));
    }

    [AllowAnonymous]
    [HttpGet("Setup")]
    public async Task<IActionResult> Setup(CancellationToken cancellationToken)
    {
        if (!CanBootstrapAdmin())
        {
            return NotFound();
        }
        if (await userManager.Users.AnyAsync(cancellationToken))
        {
            return RedirectToAction(nameof(Login));
        }
        ViewBag.RequiresBootstrapToken = !environment.IsDevelopment();
        return View(new AdminSetupViewModel());
    }

    [AllowAnonymous]
    [HttpPost("Setup")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("admin-login")]
    public async Task<IActionResult> Setup(AdminSetupViewModel model, CancellationToken cancellationToken)
    {
        if (!CanBootstrapAdmin())
        {
            return NotFound();
        }
        ViewBag.RequiresBootstrapToken = !environment.IsDevelopment();
        var configuredToken = configuration["AdminBootstrap:Token"];
        if (!environment.IsDevelopment() && !TokensMatch(model.BootstrapToken, configuredToken))
        {
            return NotFound();
        }

        ModelState.Remove(nameof(model.BootstrapToken));
        model.BootstrapToken = null;
        if (!ModelState.IsValid)
        {
            ViewBag.RequiresBootstrapToken = !environment.IsDevelopment();
            return View(model);
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(821004713)", cancellationToken);
        if (await userManager.Users.AnyAsync(cancellationToken))
        {
            return RedirectToAction(nameof(Login));
        }

        if (!await roleManager.RoleExistsAsync("Admin"))
        {
            var roleResult = await roleManager.CreateAsync(new IdentityRole("Admin"));
            if (!roleResult.Succeeded)
            {
                foreach (var error in roleResult.Errors)
                {
                    ModelState.AddModelError("", error.Description);
                }
                return View(model);
            }
        }

        var user = new IdentityUser
        {
            Id = Guid.NewGuid().ToString(),
            UserName = model.Email,
            Email = model.Email,
            EmailConfirmed = true
        };
        var result = await userManager.CreateAsync(user, model.Password);
        if (!result.Succeeded)
        {
            foreach (var error in result.Errors)
            {
                ModelState.AddModelError("", error.Description);
            }
            return View(model);
        }

        var roleAssignment = await userManager.AddToRoleAsync(user, "Admin");
        if (!roleAssignment.Succeeded)
        {
            foreach (var error in roleAssignment.Errors)
            {
                ModelState.AddModelError("", error.Description);
            }
            await userManager.DeleteAsync(user);
            return View(model);
        }
        db.AdminUsers.Add(new AdminUser
        {
            Id = Guid.NewGuid(),
            IdentityUserId = user.Id,
            DisplayName = model.DisplayName.Trim(),
            IsActive = true,
            CreatedAtUtc = DateTime.UtcNow,
            UpdatedAtUtc = DateTime.UtcNow
        });
        await db.SaveChangesAsync(cancellationToken);
        await auditLogs.WriteAsync(
            "InitialAdminCreated",
            model.Email,
            "AdminUser",
            user.Id,
            null,
            HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            user.Id);
        await transaction.CommitAsync(cancellationToken);

        await signInManager.SignInAsync(user, isPersistent: false);
        return RedirectToAction(nameof(Dashboard));
    }

    private bool CanBootstrapAdmin()
    {
        if (environment.IsDevelopment())
        {
            return true;
        }

        var token = configuration["AdminBootstrap:Token"];
        return token is { Length: >= 32 };
    }

    private static bool TokensMatch(string? suppliedToken, string? configuredToken)
    {
        if (string.IsNullOrEmpty(suppliedToken) || string.IsNullOrEmpty(configuredToken))
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(suppliedToken),
            Encoding.UTF8.GetBytes(configuredToken));
    }

    [Authorize(Roles = "Admin")]
    [HttpGet("AccessDenied")]
    public IActionResult AccessDenied()
    {
        return View();
    }

    [Authorize(Roles = "Admin")]
    [HttpGet("ChangePassword")]
    public IActionResult ChangePassword()
    {
        return View(new ChangePasswordViewModel());
    }

    [Authorize(Roles = "Admin")]
    [HttpPost("ChangePassword")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ChangePassword(ChangePasswordViewModel model)
    {
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var user = await userManager.GetUserAsync(User);
        if (user is null)
        {
            return RedirectToAction(nameof(Login));
        }

        var result = await userManager.ChangePasswordAsync(user, model.CurrentPassword, model.NewPassword);
        if (!result.Succeeded)
        {
            foreach (var error in result.Errors)
            {
                ModelState.AddModelError("", error.Description);
            }
            return View(model);
        }

        await auditLogs.WriteAsync(
            "AdminPasswordChanged",
            user.Email,
            "AdminUser",
            user.Id,
            null,
            HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            user.Id);
        await signInManager.RefreshSignInAsync(user);
        TempData["StatusMessage"] = "Password changed successfully.";
        return RedirectToAction(nameof(Dashboard));
    }

    [Authorize(Roles = "Admin")]
    [HttpGet("Ads")]
    public async Task<IActionResult> Ads(CancellationToken cancellationToken)
    {
        ViewData["Title"] = "Advertisement Settings";
        var settings = await db.AdSettings.AsNoTracking().OrderBy(x => x.Placement).ToListAsync(cancellationToken);
        return View(settings);
    }

    [Authorize(Roles = "Admin")]
    [HttpGet("Payments")]
    public async Task<IActionResult> Payments(CancellationToken cancellationToken)
    {
        ViewData["Title"] = "Payments";
        var recentPurchases = await db.Purchases.AsNoTracking()
            .Include(x => x.Note)
            .Include(x => x.Package)
            .OrderByDescending(x => x.CreatedAtUtc)
            .Take(100)
            .ToListAsync(cancellationToken);
        var recentTransactions = await db.PaymentTransactions.AsNoTracking()
            .Include(x => x.Purchase)
            .OrderByDescending(x => x.ProcessedAtUtc)
            .Take(100)
            .ToListAsync(cancellationToken);
        var settings = await db.SiteSettings.AsNoTracking()
            .Where(x => x.Key.StartsWith("Payment:"))
            .ToDictionaryAsync(x => x.Key, x => x.Value, cancellationToken);

        var model = new AdminPaymentsViewModel
        {
            RecentPurchases = recentPurchases,
            RecentTransactions = recentTransactions,
            PendingCount = await db.Purchases.CountAsync(x => x.Status == PurchaseStatus.Pending, cancellationToken),
            PaidCount = await db.Purchases.CountAsync(x => x.Status == PurchaseStatus.Paid, cancellationToken),
            FailedCount = await db.Purchases.CountAsync(x => x.Status == PurchaseStatus.Failed, cancellationToken),
            RefundedCount = await db.Purchases.CountAsync(x => x.Status == PurchaseStatus.Refunded, cancellationToken),
            PaidTotal = await db.Purchases.Where(x => x.Status == PurchaseStatus.Paid)
                .SumAsync(x => (decimal?)x.Amount, cancellationToken) ?? 0m,
            RazorpayKeysConfigured =
                !string.IsNullOrWhiteSpace(configuration["Razorpay:KeyId"]) &&
                !string.IsNullOrWhiteSpace(configuration["Razorpay:KeySecret"]),
            WebhookSecretConfigured = !string.IsNullOrWhiteSpace(configuration["Razorpay:WebhookSecret"]),
            EmailNotificationsConfigured = emailSender.IsConfigured,
            UpiId = settings.GetValueOrDefault("Payment:UpiId") ?? "",
            UpiQrImagePath = settings.GetValueOrDefault("Payment:UpiQrImagePath"),
            FeeType = settings.GetValueOrDefault("Payment:FeeType") == "percentage" ? "percentage" : "fixed",
            FeeValue = decimal.TryParse(settings.GetValueOrDefault("Payment:FeeValue"), NumberStyles.Number,
                CultureInfo.InvariantCulture, out var feeValue) ? feeValue : 0m,
            PendingUpiPurchases = await db.Purchases.AsNoTracking()
                .Include(x => x.Note)
                .Where(x => x.PaymentMethod == "UPI" && x.Status == PurchaseStatus.Pending)
                .OrderBy(x => x.CreatedAtUtc)
                .ToListAsync(cancellationToken)
        };
        return View(model);
    }

    [Authorize(Roles = "Admin")]
    [HttpPost("Payments/Settings")]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(5 * 1024 * 1024)]
    public async Task<IActionResult> SavePaymentSettings(PaymentSettingsViewModel model, CancellationToken cancellationToken)
    {
        model.UpiId = model.UpiId?.Trim();
        if (!string.IsNullOrWhiteSpace(model.UpiId) &&
            !Regex.IsMatch(model.UpiId, @"^[A-Za-z0-9._-]{2,100}@[A-Za-z0-9.-]{2,50}$"))
        {
            ModelState.AddModelError(nameof(model.UpiId), "Enter a valid UPI ID such as name@bank.");
        }
        if (model.FeeType is not ("fixed" or "percentage"))
        {
            ModelState.AddModelError(nameof(model.FeeType), "Choose a fixed or percentage fee.");
        }
        if (model.FeeType == "percentage" && model.FeeValue > 100)
        {
            ModelState.AddModelError(nameof(model.FeeValue), "Percentage fee cannot exceed 100%.");
        }
        if (!ModelState.IsValid)
        {
            TempData["ErrorMessage"] = string.Join(" ", ModelState.Values
                .SelectMany(x => x.Errors)
                .Select(x => x.ErrorMessage)
                .Where(x => !string.IsNullOrWhiteSpace(x)));
            return RedirectToAction(nameof(Payments));
        }

        var oldQrPath = await db.SiteSettings.Where(x => x.Key == "Payment:UpiQrImagePath")
            .Select(x => x.Value).FirstOrDefaultAsync(cancellationToken);
        string? newQrPath = null;
        if (model.UpiQrImage is not null)
        {
            var extension = Path.GetExtension(model.UpiQrImage.FileName).ToLowerInvariant();
            if (model.UpiQrImage.Length is <= 0 or > 4 * 1024 * 1024 ||
                extension is not (".png" or ".jpg" or ".jpeg" or ".webp"))
            {
                TempData["ErrorMessage"] = "Upload a PNG, JPG, or WebP QR image smaller than 4 MB.";
                return RedirectToAction(nameof(Payments));
            }
            await using var memory = new MemoryStream();
            await model.UpiQrImage.CopyToAsync(memory, cancellationToken);
            var content = memory.ToArray();
            var validImage =
                (extension == ".png" && content.AsSpan().StartsWith(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 })) ||
                (extension is ".jpg" or ".jpeg" && content.Length >= 3 && content[0] == 255 && content[1] == 216 && content[2] == 255) ||
                (extension == ".webp" && content.Length >= 12 &&
                    content.AsSpan(0, 4).SequenceEqual("RIFF"u8) &&
                    content.AsSpan(8, 4).SequenceEqual("WEBP"u8));
            if (!validImage)
            {
                TempData["ErrorMessage"] = "The uploaded file does not match its image format.";
                return RedirectToAction(nameof(Payments));
            }

            var webRoot = environment.WebRootPath ?? Path.Combine(environment.ContentRootPath, "wwwroot");
            var qrDirectory = Path.Combine(webRoot, "payment-qr");
            Directory.CreateDirectory(qrDirectory);
            var fileName = $"{Guid.NewGuid():N}{extension}";
            await System.IO.File.WriteAllBytesAsync(Path.Combine(qrDirectory, fileName), content, cancellationToken);
            newQrPath = $"/payment-qr/{fileName}";
        }

        await SetSiteSettingAsync("Payment:UpiId", model.UpiId ?? "", cancellationToken);
        await SetSiteSettingAsync("Payment:FeeType", model.FeeType, cancellationToken);
        await SetSiteSettingAsync("Payment:FeeValue", model.FeeValue.ToString(CultureInfo.InvariantCulture), cancellationToken);
        if (newQrPath is not null)
        {
            await SetSiteSettingAsync("Payment:UpiQrImagePath", newQrPath, cancellationToken);
        }
        await db.SaveChangesAsync(cancellationToken);

        if (newQrPath is not null && oldQrPath is not null)
        {
            var oldName = Path.GetFileName(oldQrPath);
            if (oldQrPath.StartsWith("/payment-qr/", StringComparison.Ordinal) && oldName.Length > 0)
            {
                var webRoot = environment.WebRootPath ?? Path.Combine(environment.ContentRootPath, "wwwroot");
                var oldFile = Path.Combine(webRoot, "payment-qr", oldName);
                if (System.IO.File.Exists(oldFile))
                {
                    System.IO.File.Delete(oldFile);
                }
            }
        }
        TempData["StatusMessage"] = "Payment settings saved.";
        return RedirectToAction(nameof(Payments));
    }

    private async Task SetSiteSettingAsync(string key, string value, CancellationToken cancellationToken)
    {
        var setting = await db.SiteSettings.FirstOrDefaultAsync(x => x.Key == key, cancellationToken);
        if (setting is null)
        {
            db.SiteSettings.Add(new SiteSetting
            {
                Id = Guid.NewGuid(),
                Key = key,
                Value = value,
                UpdatedAtUtc = DateTime.UtcNow
            });
        }
        else
        {
            setting.Value = value;
            setting.UpdatedAtUtc = DateTime.UtcNow;
        }
    }

    [Authorize(Roles = "Admin")]
    [HttpGet("Branches")]
    public async Task<IActionResult> Branches(CancellationToken cancellationToken)
    {
        ViewData["Title"] = "Branch Management";
        return View(new BranchManagementViewModel
        {
            Branches = await db.Branches.AsNoTracking().OrderBy(x => x.DisplayOrder).ThenBy(x => x.Name).ToListAsync(cancellationToken)
        });
    }

    [Authorize(Roles = "Admin")]
    [HttpPost("Branches")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Branches(BranchManagementViewModel model, CancellationToken cancellationToken)
    {
        var name = model.Name?.Trim() ?? "";
        var slug = SubjectSlugGenerator.Create(name);
        if (string.IsNullOrWhiteSpace(slug))
        {
            ModelState.AddModelError(nameof(model.Name), "Enter a name that contains letters or numbers.");
        }
        if (await db.Branches.AnyAsync(x => x.Name == name || x.Slug == slug, cancellationToken))
        {
            ModelState.AddModelError(nameof(model.Name), "A branch with this name already exists.");
        }
        if (!ModelState.IsValid)
        {
            ViewData["Title"] = "Branch Management";
            model.Branches = await db.Branches.AsNoTracking().OrderBy(x => x.DisplayOrder).ThenBy(x => x.Name).ToListAsync(cancellationToken);
            return View(model);
        }

        var now = DateTime.UtcNow;
        var branch = new Branch
        {
            Id = Guid.NewGuid(),
            Name = name,
            Slug = slug,
            ShortDescription = model.ShortDescription?.Trim(),
            DisplayOrder = model.DisplayOrder,
            IsActive = true,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
        db.Branches.Add(branch);
        await db.SaveChangesAsync(cancellationToken);
        await auditLogs.WriteAsync("BranchCreated", User.Identity?.Name, "Branch", branch.Id.ToString(), branch.Name,
            HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown");
        TempData["StatusMessage"] = "Branch added.";
        return RedirectToAction(nameof(Branches));
    }

    [Authorize(Roles = "Admin")]
    [HttpPost("Branches/{id:guid}/Toggle")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleBranch(Guid id, CancellationToken cancellationToken)
    {
        var branch = await db.Branches.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (branch is null)
        {
            return NotFound();
        }
        branch.IsActive = !branch.IsActive;
        branch.UpdatedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        await auditLogs.WriteAsync("BranchStatusChanged", User.Identity?.Name, "Branch", branch.Id.ToString(), branch.IsActive ? "Active" : "Inactive",
            HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown");
        TempData["StatusMessage"] = $"Branch {(branch.IsActive ? "activated" : "deactivated")}.";
        return RedirectToAction(nameof(Branches));
    }

    [Authorize(Roles = "Admin")]
    [HttpGet("Semesters")]
    public async Task<IActionResult> Semesters(CancellationToken cancellationToken)
    {
        ViewData["Title"] = "Semester Management";
        return View(await BuildSemesterManagementModelAsync(cancellationToken));
    }

    [Authorize(Roles = "Admin")]
    [HttpPost("Semesters")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Semesters(SemesterManagementViewModel model, CancellationToken cancellationToken)
    {
        if (!await db.Branches.AnyAsync(x => x.Id == model.BranchId, cancellationToken))
        {
            ModelState.AddModelError(nameof(model.BranchId), "Select a valid branch.");
        }
        if (await db.Semesters.AnyAsync(x => x.BranchId == model.BranchId && x.Number == model.Number, cancellationToken))
        {
            ModelState.AddModelError(nameof(model.Number), "This semester already exists for the selected branch.");
        }
        if (!ModelState.IsValid)
        {
            ViewData["Title"] = "Semester Management";
            model.Branches = await db.Branches.AsNoTracking().OrderBy(x => x.DisplayOrder).ThenBy(x => x.Name).ToListAsync(cancellationToken);
            model.Semesters = await db.Semesters.AsNoTracking().Include(x => x.Branch).OrderBy(x => x.Branch.DisplayOrder).ThenBy(x => x.Number).ToListAsync(cancellationToken);
            return View(model);
        }

        var now = DateTime.UtcNow;
        db.Semesters.Add(new Semester
        {
            Id = Guid.NewGuid(),
            BranchId = model.BranchId,
            Number = model.Number,
            Name = $"Semester {model.Number}",
            IsActive = true,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        });
        await db.SaveChangesAsync(cancellationToken);
        TempData["StatusMessage"] = "Semester added.";
        return RedirectToAction(nameof(Semesters));
    }

    [Authorize(Roles = "Admin")]
    [HttpPost("Semesters/{id:guid}/Toggle")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleSemester(Guid id, CancellationToken cancellationToken)
    {
        var semester = await db.Semesters.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (semester is null)
        {
            return NotFound();
        }
        semester.IsActive = !semester.IsActive;
        semester.UpdatedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        TempData["StatusMessage"] = $"Semester {(semester.IsActive ? "activated" : "deactivated")}.";
        return RedirectToAction(nameof(Semesters));
    }

    [Authorize(Roles = "Admin")]
    [HttpGet("Subjects")]
    public async Task<IActionResult> Subjects(CancellationToken cancellationToken)
    {
        ViewData["Title"] = "Subject Management";
        return View(await BuildSubjectManagementModelAsync(cancellationToken));
    }

    [Authorize(Roles = "Admin")]
    [HttpPost("Subjects")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Subjects(SubjectManagementViewModel model, CancellationToken cancellationToken)
    {
        var semester = await db.Semesters.FirstOrDefaultAsync(
            x => x.Id == model.SemesterId && x.BranchId == model.BranchId, cancellationToken);
        if (semester is null)
        {
            ModelState.AddModelError(nameof(model.SemesterId), "Select a semester belonging to the selected branch.");
        }
        var name = model.Name?.Trim() ?? "";
        var slug = SubjectSlugGenerator.Create(name);
        if (string.IsNullOrWhiteSpace(slug))
        {
            ModelState.AddModelError(nameof(model.Name), "Enter a name that contains letters or numbers.");
        }
        if (await db.Subjects.AnyAsync(
            x => x.BranchId == model.BranchId && x.SemesterId == model.SemesterId && x.Slug == slug, cancellationToken))
        {
            ModelState.AddModelError(nameof(model.Name), "This subject already exists for the selected branch and semester.");
        }
        if (!ModelState.IsValid)
        {
            ViewData["Title"] = "Subject Management";
            model.Branches = await db.Branches.AsNoTracking().OrderBy(x => x.DisplayOrder).ThenBy(x => x.Name).ToListAsync(cancellationToken);
            model.Semesters = await db.Semesters.AsNoTracking().Include(x => x.Branch).OrderBy(x => x.Branch.DisplayOrder).ThenBy(x => x.Number).ToListAsync(cancellationToken);
            model.Subjects = await db.Subjects.AsNoTracking().Include(x => x.Branch).Include(x => x.Semester)
                .OrderBy(x => x.Branch.DisplayOrder).ThenBy(x => x.Semester.Number).ThenBy(x => x.Name).ToListAsync(cancellationToken);
            return View(model);
        }

        var now = DateTime.UtcNow;
        db.Subjects.Add(new Subject
        {
            Id = Guid.NewGuid(),
            BranchId = model.BranchId,
            SemesterId = model.SemesterId,
            Name = name,
            Slug = slug,
            IsActive = true,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        });
        await db.SaveChangesAsync(cancellationToken);
        TempData["StatusMessage"] = "Subject added.";
        return RedirectToAction(nameof(Subjects));
    }

    [Authorize(Roles = "Admin")]
    [HttpPost("Subjects/{id:guid}/Toggle")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleSubject(Guid id, CancellationToken cancellationToken)
    {
        var subject = await db.Subjects.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (subject is null)
        {
            return NotFound();
        }
        subject.IsActive = !subject.IsActive;
        subject.UpdatedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        TempData["StatusMessage"] = $"Subject {(subject.IsActive ? "activated" : "deactivated")}.";
        return RedirectToAction(nameof(Subjects));
    }

    [Authorize(Roles = "Admin")]
    [HttpPost("Ads")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Ads(
        string? placement,
        bool isEnabled,
        string? publisherId,
        string? adUnitId,
        string? adsTxtContent,
        CancellationToken cancellationToken)
    {
        publisherId = publisherId?.Trim();
        adUnitId = adUnitId?.Trim();
        adsTxtContent = adsTxtContent?.Trim();
        if (string.IsNullOrWhiteSpace(placement) || !AdPlacements.Contains(placement))
        {
            return BadRequest();
        }
        if (placement.Length > 100 ||
            (publisherId?.Length > 50) ||
            (adUnitId?.Length > 50) ||
            (adsTxtContent?.Length > 5000) ||
            (isEnabled &&
                (publisherId is null || !Regex.IsMatch(publisherId, "^ca-pub-\\d{10,20}$") ||
                 adUnitId is null || !Regex.IsMatch(adUnitId, "^\\d{5,20}$"))))
        {
            TempData["ErrorMessage"] = "Enter a valid AdSense publisher ID and numeric ad unit ID before enabling a placement.";
            return RedirectToAction(nameof(Ads));
        }

        var setting = await db.AdSettings.FirstOrDefaultAsync(x => x.Placement == placement, cancellationToken);
        if (setting is null)
        {
            setting = new AdSetting { Id = Guid.NewGuid(), Placement = placement };
            db.AdSettings.Add(setting);
        }
        setting.IsEnabled = isEnabled;
        setting.PublisherId = publisherId;
        setting.AdUnitId = adUnitId;
        setting.AdsTxtContent = adsTxtContent;
        setting.UpdatedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync();
        TempData["StatusMessage"] = "Advertisement settings saved.";
        return RedirectToAction(nameof(Ads));
    }

    [Authorize(Roles = "Admin")]
    [HttpGet("Packages")]
    public async Task<IActionResult> Packages(CancellationToken cancellationToken)
    {
        ViewData["Title"] = "Package Management";
        return View(await BuildPackageManagementModelAsync(cancellationToken));
    }

    [Authorize(Roles = "Admin")]
    [HttpPost("Packages")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Packages(PackageManagementViewModel model, CancellationToken cancellationToken)
    {
        var semester = await db.Semesters.FirstOrDefaultAsync(
            x => x.Id == model.SemesterId && x.BranchId == model.BranchId && x.IsActive &&
                 x.Branch.IsActive, cancellationToken);
        if (semester is null)
        {
            ModelState.AddModelError(nameof(model.SemesterId), "Select an active semester belonging to the selected branch.");
        }
        if (model.DiscountedPrice > model.OriginalPrice)
        {
            ModelState.AddModelError(nameof(model.DiscountedPrice), "Discounted price cannot exceed the original price.");
        }
        if (model.SelectedNoteIds.Count == 0)
        {
            ModelState.AddModelError(nameof(model.SelectedNoteIds), "Select at least one published note for the package.");
        }
        var selectedNotes = await db.Notes.Where(x =>
            model.SelectedNoteIds.Contains(x.Id) &&
            x.IsPublished && x.BranchId == model.BranchId && x.SemesterId == model.SemesterId)
            .ToListAsync(cancellationToken);
        if (selectedNotes.Count != model.SelectedNoteIds.Distinct().Count())
        {
            ModelState.AddModelError(nameof(model.SelectedNoteIds), "All selected notes must be published and belong to this branch and semester.");
        }
        if (!ModelState.IsValid)
        {
            ViewData["Title"] = "Package Management";
            await LoadPackageManagementListsAsync(model, cancellationToken);
            return View(model);
        }

        var now = DateTime.UtcNow;
        var package = new Package
        {
            Id = Guid.NewGuid(),
            Title = model.Title.Trim(),
            BranchId = model.BranchId,
            SemesterId = model.SemesterId,
            Description = model.Description?.Trim(),
            OriginalPrice = model.OriginalPrice,
            DiscountedPrice = model.DiscountedPrice,
            IsActive = true,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
        foreach (var note in selectedNotes)
        {
            package.PackageNotes.Add(new PackageNote { PackageId = package.Id, NoteId = note.Id });
        }
        db.Packages.Add(package);
        await db.SaveChangesAsync(cancellationToken);
        await auditLogs.WriteAsync("PackageCreated", User.Identity?.Name, "Package", package.Id.ToString(), package.Title,
            HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown");
        TempData["StatusMessage"] = "Package created.";
        return RedirectToAction(nameof(Packages));
    }

    [Authorize(Roles = "Admin")]
    [HttpPost("Packages/{id:guid}/Toggle")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> TogglePackage(Guid id, CancellationToken cancellationToken)
    {
        var package = await db.Packages.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (package is null)
        {
            return NotFound();
        }
        package.IsActive = !package.IsActive;
        package.UpdatedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        TempData["StatusMessage"] = $"Package {(package.IsActive ? "activated" : "deactivated")}.";
        return RedirectToAction(nameof(Packages));
    }

    [Authorize(Roles = "Admin")]
    [HttpGet("Reports")]
    public async Task<IActionResult> Reports(CancellationToken cancellationToken)
    {
        ViewData["Title"] = "Reports";
        ViewBag.TotalVisitors = await db.VisitorVisits.Select(x => x.VisitorIdHash).Distinct().CountAsync(cancellationToken);
        ViewBag.ReadingSessions = await db.ReadingSessions.CountAsync(cancellationToken);
        ViewBag.Downloads = await db.DownloadLogs.CountAsync(cancellationToken);
        ViewBag.PaidPurchases = await db.Purchases.CountAsync(x => x.Status == PurchaseStatus.Paid, cancellationToken);
        ViewBag.Revenue = await db.Purchases.Where(x => x.Status == PurchaseStatus.Paid).SumAsync(x => (decimal?)x.Amount, cancellationToken) ?? 0m;
        ViewBag.IndividualRevenue = await db.Purchases.Where(x => x.Status == PurchaseStatus.Paid && x.NoteId != null).SumAsync(x => (decimal?)x.Amount, cancellationToken) ?? 0m;
        ViewBag.PackageRevenue = await db.Purchases.Where(x => x.Status == PurchaseStatus.Paid && x.PackageId != null).SumAsync(x => (decimal?)x.Amount, cancellationToken) ?? 0m;
        return View();
    }

    [Authorize(Roles = "Admin")]
    [HttpGet("Visitors")]
    public async Task<IActionResult> Visitors(int page = 1, CancellationToken cancellationToken = default)
    {
        page = Math.Max(1, page);
        const int pageSize = 50;
        var visits = db.VisitorVisits.AsNoTracking().OrderByDescending(x => x.VisitedAtUtc);
        var total = await visits.CountAsync(cancellationToken);
        ViewBag.TotalVisits = total;
        ViewBag.UniqueVisitors = await db.VisitorVisits.Select(x => x.VisitorIdHash).Distinct().CountAsync(cancellationToken);
        ViewBag.Page = page;
        ViewBag.TotalPages = (int)Math.Ceiling(total / (double)pageSize);
        ViewBag.Visits = await visits.Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(cancellationToken);
        ViewData["Title"] = "Visitor Records";
        return View();
    }

    private async Task<SemesterManagementViewModel> BuildSemesterManagementModelAsync(CancellationToken cancellationToken)
    {
        return new SemesterManagementViewModel
        {
            Branches = await db.Branches.AsNoTracking().OrderBy(x => x.DisplayOrder).ThenBy(x => x.Name).ToListAsync(cancellationToken),
            Semesters = await db.Semesters.AsNoTracking().Include(x => x.Branch)
                .OrderBy(x => x.Branch.DisplayOrder).ThenBy(x => x.Number).ToListAsync(cancellationToken)
        };
    }

    private async Task<SubjectManagementViewModel> BuildSubjectManagementModelAsync(CancellationToken cancellationToken)
    {
        return new SubjectManagementViewModel
        {
            Branches = await db.Branches.AsNoTracking().OrderBy(x => x.DisplayOrder).ThenBy(x => x.Name).ToListAsync(cancellationToken),
            Semesters = await db.Semesters.AsNoTracking().Include(x => x.Branch)
                .OrderBy(x => x.Branch.DisplayOrder).ThenBy(x => x.Number).ToListAsync(cancellationToken),
            Subjects = await db.Subjects.AsNoTracking().Include(x => x.Branch).Include(x => x.Semester)
                .OrderBy(x => x.Branch.DisplayOrder).ThenBy(x => x.Semester.Number).ThenBy(x => x.Name).ToListAsync(cancellationToken)
        };
    }

    private async Task<PackageManagementViewModel> BuildPackageManagementModelAsync(CancellationToken cancellationToken)
    {
        var model = new PackageManagementViewModel();
        await LoadPackageManagementListsAsync(model, cancellationToken);
        return model;
    }

    private async Task LoadPackageManagementListsAsync(PackageManagementViewModel model, CancellationToken cancellationToken)
    {
        model.Branches = await db.Branches.AsNoTracking().Where(x => x.IsActive)
            .OrderBy(x => x.DisplayOrder).ThenBy(x => x.Name).ToListAsync(cancellationToken);
        model.Semesters = await db.Semesters.AsNoTracking().Include(x => x.Branch)
            .Where(x => x.IsActive && x.Branch.IsActive).OrderBy(x => x.Branch.DisplayOrder).ThenBy(x => x.Number)
            .ToListAsync(cancellationToken);
        model.AvailableNotes = await db.Notes.AsNoTracking().Include(x => x.Branch).Include(x => x.Semester)
            .Where(x => x.IsPublished && x.Branch.IsActive && x.Semester.IsActive && x.Subject.IsActive)
            .OrderBy(x => x.Branch.DisplayOrder).ThenBy(x => x.Semester.Number).ThenBy(x => x.Title)
            .ToListAsync(cancellationToken);
        model.Packages = await db.Packages.AsNoTracking().Include(x => x.Branch).Include(x => x.Semester)
            .Include(x => x.PackageNotes).OrderBy(x => x.Title).ToListAsync(cancellationToken);
    }

}
