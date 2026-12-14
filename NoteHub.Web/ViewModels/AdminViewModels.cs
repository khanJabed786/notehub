using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Http;
using NoteHub.Core.Entities;

namespace NoteHub.Web.ViewModels;

public sealed class AdminLoginViewModel
{
    [Required, EmailAddress, StringLength(254)]
    public string Email { get; set; } = "";

    [Required, DataType(DataType.Password), StringLength(256)]
    public string Password { get; set; } = "";

    public bool RememberMe { get; set; }
    public string? ReturnUrl { get; set; }
}

public sealed class AdminSetupViewModel
{
    [StringLength(256)]
    public string? BootstrapToken { get; set; }

    [Required, StringLength(100)]
    public string DisplayName { get; set; } = "";

    [Required, EmailAddress, StringLength(254)]
    public string Email { get; set; } = "";

    [Required, DataType(DataType.Password), StringLength(256)]
    public string Password { get; set; } = "";

    [Required, DataType(DataType.Password), Compare(nameof(Password))]
    public string ConfirmPassword { get; set; } = "";
}

public sealed class ChangePasswordViewModel
{
    [Required, DataType(DataType.Password)]
    public string CurrentPassword { get; set; } = "";

    [Required, DataType(DataType.Password), StringLength(256)]
    public string NewPassword { get; set; } = "";

    [Required, DataType(DataType.Password), Compare(nameof(NewPassword))]
    public string ConfirmPassword { get; set; } = "";
}

public sealed class AdminPaymentsViewModel
{
    public required IReadOnlyList<Purchase> RecentPurchases { get; init; }
    public required IReadOnlyList<PaymentTransaction> RecentTransactions { get; init; }
    public int PendingCount { get; init; }
    public int PaidCount { get; init; }
    public int FailedCount { get; init; }
    public int RefundedCount { get; init; }
    public decimal PaidTotal { get; init; }
    public bool RazorpayKeysConfigured { get; init; }
    public bool WebhookSecretConfigured { get; init; }
    public bool EmailNotificationsConfigured { get; init; }
    public string UpiId { get; init; } = "";
    public string? UpiQrImagePath { get; init; }
    public string FeeType { get; init; } = "fixed";
    public decimal FeeValue { get; init; }
    public required IReadOnlyList<Purchase> PendingUpiPurchases { get; init; }
}

public sealed class PaymentSettingsViewModel
{
    [StringLength(100)]
    public string? UpiId { get; set; }

    [RegularExpression("fixed|percentage", ErrorMessage = "Choose a fixed or percentage fee.")]
    public string FeeType { get; set; } = "fixed";

    [Range(typeof(decimal), "0", "100000")]
    public decimal FeeValue { get; set; }

    public IFormFile? UpiQrImage { get; set; }
}

public sealed class PublicFeedbackViewModel
{
    [Required, RegularExpression("Like|Suggestion|Improvement|Feature request")]
    public string Category { get; set; } = "Suggestion";

    [Required, StringLength(3000, MinimumLength = 5)]
    public string Message { get; set; } = "";

    [Required, EmailAddress, StringLength(254)]
    public string Email { get; set; } = "";
}

public sealed class AdminNoteEditViewModel : IValidatableObject
{
    [Required, StringLength(200)]
    public string Title { get; set; } = "";

    [StringLength(2000)]
    public string? Description { get; set; }

    [Required]
    public Guid BranchId { get; set; }

    [Required]
    public Guid SemesterId { get; set; }

    [Required, StringLength(150)]
    public string SubjectName { get; set; } = "";

    [Range(typeof(decimal), "0", "100000")]
    public decimal DownloadPrice { get; set; }

    [Range(typeof(decimal), "0", "100000")]
    public decimal SolutionPrice { get; set; }

    [StringLength(500)]
    public string? SolutionVideoUrl { get; set; }

    [StringLength(100)]
    public string? UpiId { get; set; }

    public bool IsDownloadable { get; set; }
    public bool IsVerified { get; set; }
    public bool IsPublished { get; set; }
    public bool IsPreviousYearQuestion { get; set; }
    [StringLength(120)]
    public string? ExamName { get; set; }
    [Range(1950, 2100)]
    public int? ExamYear { get; set; }
    public IFormFile? Pdf { get; set; }
    public List<IFormFile> Files { get; set; } = [];
    public IFormFile? SolutionFile { get; set; }
    public bool RemoveSolution { get; set; }
    public IFormFile? UpiQrImage { get; set; }
    public bool RemoveUpiQrImage { get; set; }
    public string? CurrentUpiQrImagePath { get; set; }
    public IReadOnlyList<NoteAttachment> CurrentAttachments { get; set; } = Array.Empty<NoteAttachment>();
    public IReadOnlyList<Branch> Branches { get; set; } = Array.Empty<Branch>();
    public IReadOnlyList<Semester> Semesters { get; set; } = Array.Empty<Semester>();

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) =>
        PreviousYearQuestionMetadataValidation.Validate(
            IsPreviousYearQuestion, ExamName, ExamYear, SolutionFile)
            .Concat(IsPreviousYearQuestion
                ? YouTubeVideoUrlValidation.Validate(SolutionVideoUrl)
                : []);
}

public sealed class BranchManagementViewModel
{
    [Required, StringLength(100)]
    public string Name { get; set; } = "";

    [StringLength(500)]
    public string? ShortDescription { get; set; }

    [Range(0, 10000)]
    public int DisplayOrder { get; set; }

    public IReadOnlyList<Branch> Branches { get; set; } = Array.Empty<Branch>();
}

public sealed class SemesterManagementViewModel
{
    [Required]
    public Guid BranchId { get; set; }

    [Range(1, 8)]
    public int Number { get; set; } = 1;

    public IReadOnlyList<Branch> Branches { get; set; } = Array.Empty<Branch>();
    public IReadOnlyList<Semester> Semesters { get; set; } = Array.Empty<Semester>();
}

public sealed class SubjectManagementViewModel
{
    [Required]
    public Guid BranchId { get; set; }

    [Required]
    public Guid SemesterId { get; set; }

    [Required, StringLength(150)]
    public string Name { get; set; } = "";

    public IReadOnlyList<Branch> Branches { get; set; } = Array.Empty<Branch>();
    public IReadOnlyList<Semester> Semesters { get; set; } = Array.Empty<Semester>();
    public IReadOnlyList<Subject> Subjects { get; set; } = Array.Empty<Subject>();
}

public sealed class PackageManagementViewModel
{
    [Required, StringLength(200)]
    public string Title { get; set; } = "";

    [Required]
    public Guid BranchId { get; set; }

    [Required]
    public Guid SemesterId { get; set; }

    [StringLength(2000)]
    public string? Description { get; set; }

    [Range(typeof(decimal), "0", "100000")]
    public decimal OriginalPrice { get; set; }

    [Range(typeof(decimal), "0.01", "100000")]
    public decimal DiscountedPrice { get; set; }

    public List<Guid> SelectedNoteIds { get; set; } = [];
    public IReadOnlyList<Branch> Branches { get; set; } = Array.Empty<Branch>();
    public IReadOnlyList<Semester> Semesters { get; set; } = Array.Empty<Semester>();
    public IReadOnlyList<Note> AvailableNotes { get; set; } = Array.Empty<Note>();
    public IReadOnlyList<Package> Packages { get; set; } = Array.Empty<Package>();
}
