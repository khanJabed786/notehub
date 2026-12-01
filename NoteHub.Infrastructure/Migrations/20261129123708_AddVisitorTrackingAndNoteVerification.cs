using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NoteHub.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddVisitorTrackingAndNoteVerification : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsVerified",
                table: "Notes",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.Sql("""
                UPDATE "Notes"
                SET "IsVerified" = TRUE
                WHERE "IsPublished" = TRUE;
                """);

            migrationBuilder.CreateTable(
                name: "VisitorVisits",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VisitorIdHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Path = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    VisitedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VisitorVisits", x => x.Id);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_Notes_PublishedRequiresVerification",
                table: "Notes",
                sql: "NOT \"IsPublished\" OR \"IsVerified\"");

            migrationBuilder.CreateIndex(
                name: "IX_VisitorVisits_VisitedAtUtc",
                table: "VisitorVisits",
                column: "VisitedAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_VisitorVisits_VisitorIdHash",
                table: "VisitorVisits",
                column: "VisitorIdHash");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "VisitorVisits");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Notes_PublishedRequiresVerification",
                table: "Notes");

            migrationBuilder.DropColumn(
                name: "IsVerified",
                table: "Notes");
        }
    }
}
