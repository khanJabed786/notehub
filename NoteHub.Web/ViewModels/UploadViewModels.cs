using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Http;
using NoteHub.Core.Entities;

namespace NoteHub.Web.ViewModels;

public sealed class AdminUploadViewModel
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
    [Required] public IFormFile? Pdf { get; set; }
    public IFormFile? CoverImage { get; set; }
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
    [Required] public IFormFile? Pdf { get; set; }
    [Required]
    public bool CopyrightConfirmed { get; set; }
    [Required]
    public bool TermsAccepted { get; set; }
}
