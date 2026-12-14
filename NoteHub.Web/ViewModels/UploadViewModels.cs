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
    [Range(0, 100000)]
    public decimal SolutionPrice { get; set; }
    [StringLength(500)]
    public string? SolutionVideoUrl { get; set; }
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
            IsPreviousYearQuestion, ExamName, ExamYear, SolutionFile)
            .Concat(IsPreviousYearQuestion
                ? YouTubeVideoUrlValidation.Validate(SolutionVideoUrl)
                : [])
            .Concat(IsPreviousYearQuestion
                ? SolutionPriceValidation.Validate(SolutionPrice, SolutionFile)
                : []);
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

internal static class YouTubeVideoUrlValidation
{
    public static IEnumerable<ValidationResult> Validate(string? url)
    {
        if (!string.IsNullOrWhiteSpace(url) && !TryGetVideoId(url, out _))
        {
            yield return new ValidationResult(
                "Enter a valid YouTube video URL.",
                [nameof(AdminUploadViewModel.SolutionVideoUrl)]);
        }
    }

    public static bool TryGetVideoId(string url, out string videoId)
    {
        videoId = "";
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps)
        {
            return false;
        }

        var host = uri.Host.ToLowerInvariant();
        if (host is "youtu.be" or "www.youtu.be")
        {
            videoId = uri.AbsolutePath.Trim('/');
        }
        else if (host is "youtube.com" or "www.youtube.com" or "m.youtube.com")
        {
            var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (uri.AbsolutePath == "/watch")
            {
                videoId = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(uri.Query)
                    .TryGetValue("v", out var value) ? value.ToString() : "";
            }
            else if (segments.Length == 2 && segments[0] is "embed" or "shorts")
            {
                videoId = segments[1];
            }
        }

        return videoId.Length == 11 &&
            videoId.All(character => char.IsAsciiLetterOrDigit(character) || character is '_' or '-');
    }
}

internal static class SolutionPriceValidation
{
    public static IEnumerable<ValidationResult> Validate(decimal price, IFormFile? solutionFile)
    {
        if (price > 0 && solutionFile is not { Length: > 0 })
        {
            yield return new ValidationResult(
                "Add a solution PDF before setting a solution price.",
                [nameof(AdminUploadViewModel.SolutionFile)]);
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
