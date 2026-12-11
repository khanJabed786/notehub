using System.ComponentModel.DataAnnotations;
using NoteHub.Web.ViewModels;

namespace NoteHub.Tests;

public sealed class PreviousYearQuestionValidationTests
{
    [Fact]
    public void PyqRequiresExamNameAndYear()
    {
        var model = CreateValidUpload();
        model.IsPreviousYearQuestion = true;

        var errors = Validate(model);

        Assert.Contains(errors, x => x.MemberNames.Contains(nameof(model.ExamName)));
        Assert.Contains(errors, x => x.MemberNames.Contains(nameof(model.ExamYear)));
    }

    [Fact]
    public void PyqWithExamNameAndYearIsValid()
    {
        var model = CreateValidUpload();
        model.IsPreviousYearQuestion = true;
        model.ExamName = "University examination";
        model.ExamYear = 2025;

        Assert.Empty(Validate(model));
    }

    [Fact]
    public void RegularNoteDoesNotRequireExamMetadata()
    {
        var model = CreateValidUpload();

        Assert.Empty(Validate(model));
    }

    private static AdminUploadViewModel CreateValidUpload() => new()
    {
        Title = "Question paper",
        SubjectName = "Mathematics"
    };

    private static IReadOnlyList<ValidationResult> Validate(AdminUploadViewModel model)
    {
        var errors = new List<ValidationResult>();
        Validator.TryValidateObject(model, new ValidationContext(model), errors, validateAllProperties: true);
        return errors;
    }
}
