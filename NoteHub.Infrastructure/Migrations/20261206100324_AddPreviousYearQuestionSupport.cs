using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NoteHub.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddPreviousYearQuestionSupport : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ExamName",
                table: "Notes",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ExamYear",
                table: "Notes",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsPreviousYearQuestion",
                table: "Notes",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "IsSolution",
                table: "NoteAttachments",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddCheckConstraint(
                name: "CK_Notes_PreviousYearQuestionMetadata",
                table: "Notes",
                sql: "NOT \"IsPreviousYearQuestion\" OR (length(trim(\"ExamName\")) > 0 AND \"ExamYear\" BETWEEN 1950 AND 2100)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Notes_PreviousYearQuestionMetadata",
                table: "Notes");

            migrationBuilder.DropColumn(
                name: "ExamName",
                table: "Notes");

            migrationBuilder.DropColumn(
                name: "ExamYear",
                table: "Notes");

            migrationBuilder.DropColumn(
                name: "IsPreviousYearQuestion",
                table: "Notes");

            migrationBuilder.DropColumn(
                name: "IsSolution",
                table: "NoteAttachments");
        }
    }
}
