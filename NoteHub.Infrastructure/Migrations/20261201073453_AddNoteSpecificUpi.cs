using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NoteHub.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddNoteSpecificUpi : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "UpiId",
                table: "Notes",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UpiQrImagePath",
                table: "Notes",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "UpiId",
                table: "Notes");

            migrationBuilder.DropColumn(
                name: "UpiQrImagePath",
                table: "Notes");
        }
    }
}
