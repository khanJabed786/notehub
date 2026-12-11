using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Http;
using NoteHub.Core.Entities;

namespace NoteHub.Web.ViewModels;

public sealed class AdminUploadViewModel : IValidatableObject
{
    [Required, StringLength(200)]
    public string Title { get; set; } = "";
    [StringLength(2000)]
    public string? Description { get; set; }
    [Required] public Guid BranchId { get; set; }
    [Required] public Guid SemesterId { get; set; }
    [Required, StringLength(150)]
    public string SubjectName { get; set; } = "";
    [Range(0, 100000)]
    public decimal DownloadPrice { get; set; }
    public bool IsPublished { get; set; }
    public bool IsDownloadable { get; set; } = true;
    public bool IsPreviousYearQuestion { get; set; }
    [StringLength(120)]
    public string? ExamName { get; set; }
    [Range(1950, 2100)]
    public int? ExamYear { get; set; }
    public List<IFormFile> Files { get; set; } = [];
    public IFormFile? SolutionFile { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) =>
        PreviousYearQuestionMetadataValidation.Validate(
            IsPreviousYearQuestion, ExamName, ExamYear, SolutionFile);
}

internal static class PreviousYearQuestionMetadataValidation
{
    public static IEnumerable<ValidationResult> Validate(
        bool isPreviousYearQuestion,
        string? examName,
        int? examYear,
        IFormFile? solutionFile)
    {
        if (isPreviousYearQuestion)
        {
            if (string.IsNullOrWhiteSpace(examName))
            {
                yield return new ValidationResult("Enter the exam or board name for a PYQ.", [nameof(AdminUploadViewModel.ExamName)]);
            }
            if (!examYear.HasValue)
            {
                yield return new ValidationResult("Enter the exam year for a PYQ.", [nameof(AdminUploadViewModel.ExamYear)]);
            }
        }
        else if (solutionFile is { Length: > 0 })
        {
            yield return new ValidationResult("A solution file can only be added to a PYQ.", [nameof(AdminUploadViewModel.SolutionFile)]);
        }
    }
}

public sealed class BulkUploadViewModel
{
    public List<IFormFile> Files { get; set; } = [];

    [Required]
    public Guid BranchId { get; set; }

    [Required]
    public Guid SemesterId { get; set; }

    [Required, StringLength(150)]
    public string SubjectName { get; set; } = "";

    [Range(0, 100000)]
    public decimal DownloadPrice { get; set; }

    public IReadOnlyList<Branch> Branches { get; set; } = Array.Empty<Branch>();
    public IReadOnlyList<Semester> Semesters { get; set; } = Array.Empty<Semester>();
}

public sealed class SubmissionViewModel
{
    [StringLength(100)]
    public string? ContributorName { get; set; }
    [EmailAddress, StringLength(254)]
    public string? Email { get; set; }
    [Required, StringLength(200)]
    public string Title { get; set; } = "";
    [Required] public Guid BranchId { get; set; }
    [Required] public Guid SemesterId { get; set; }
    [Required, StringLength(150)]
    public string SubjectName { get; set; } = "";
    [StringLength(2000)]
    public string? Description { get; set; }
    public List<IFormFile> Files { get; set; } = [];
    [Required]
    public bool CopyrightConfirmed { get; set; }
    [Required]
    public bool TermsAccepted { get; set; }
}
