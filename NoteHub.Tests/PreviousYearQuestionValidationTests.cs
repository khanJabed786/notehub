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

    [Theory]
    [InlineData("https://www.youtube.com/watch?v=abcdefghijk")]
    [InlineData("https://youtu.be/abcdefghijk")]
    [InlineData("https://www.youtube.com/embed/abcdefghijk")]
    [InlineData("https://www.youtube.com/shorts/abcdefghijk")]
    public void PyqAcceptsSupportedYoutubeVideoLinks(string url)
    {
        var model = CreateValidUpload();
        model.IsPreviousYearQuestion = true;
        model.ExamName = "University examination";
        model.ExamYear = 2025;
        model.SolutionVideoUrl = url;

        Assert.Empty(Validate(model));
    }

    [Theory]
    [InlineData("http://www.youtube.com/watch?v=abcdefghijk")]
    [InlineData("https://youtube.com.example.org/watch?v=abcdefghijk")]
    [InlineData("https://www.youtube.com/watch?v=not-a-valid-id")]
    public void PyqRejectsInvalidYoutubeVideoLinks(string url)
    {
        var model = CreateValidUpload();
        model.IsPreviousYearQuestion = true;
        model.ExamName = "University examination";
        model.ExamYear = 2025;
        model.SolutionVideoUrl = url;

        Assert.Contains(
            Validate(model),
            error => error.MemberNames.Contains(nameof(model.SolutionVideoUrl)));
    }

    [Fact]
    public void PaidSolutionRequiresSolutionFile()
    {
        var model = CreateValidUpload();
        model.IsPreviousYearQuestion = true;
        model.ExamName = "University examination";
        model.ExamYear = 2025;
        model.SolutionPrice = 49;

        Assert.Contains(
            Validate(model),
            error => error.MemberNames.Contains(nameof(model.SolutionFile)));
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
