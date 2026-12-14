using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NoteHub.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddSeparatePyqSolutions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsSolutionPurchase",
                table: "Purchases",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "SolutionPrice",
                table: "Notes",
                type: "numeric(10,2)",
                precision: 10,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "SolutionVideoUrl",
                table: "Notes",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "SolutionEntitlements",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PurchaseId = table.Column<Guid>(type: "uuid", nullable: false),
                    NoteId = table.Column<Guid>(type: "uuid", nullable: false),
                    ExpiresAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Revoked = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SolutionEntitlements", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SolutionEntitlements_Notes_NoteId",
                        column: x => x.NoteId,
                        principalTable: "Notes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_SolutionEntitlements_Purchases_PurchaseId",
                        column: x => x.PurchaseId,
                        principalTable: "Purchases",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.Sql("""
                UPDATE "Notes" AS note
                SET "SolutionPrice" = note."DownloadPrice"
                WHERE note."IsPreviousYearQuestion" = TRUE
                  AND EXISTS (
                      SELECT 1
                      FROM "NoteAttachments" AS attachment
                      WHERE attachment."NoteId" = note."Id"
                        AND attachment."IsSolution" = TRUE
                  );

                INSERT INTO "SolutionEntitlements"
                    ("Id", "PurchaseId", "NoteId", "ExpiresAtUtc", "Revoked", "CreatedAtUtc")
                SELECT DISTINCT ON (entitlement."PurchaseId", entitlement."NoteId")
                       gen_random_uuid(), entitlement."PurchaseId", entitlement."NoteId",
                       entitlement."ExpiresAtUtc", FALSE, entitlement."CreatedAtUtc"
                FROM "DownloadEntitlements" AS entitlement
                JOIN "Purchases" AS purchase ON purchase."Id" = entitlement."PurchaseId"
                JOIN "Notes" AS note ON note."Id" = entitlement."NoteId"
                WHERE purchase."Status" = 1
                  AND entitlement."Revoked" = FALSE
                  AND entitlement."ExpiresAtUtc" > now()
                  AND note."IsPreviousYearQuestion" = TRUE
                  AND EXISTS (
                      SELECT 1
                      FROM "NoteAttachments" AS attachment
                      WHERE attachment."NoteId" = note."Id"
                        AND attachment."IsSolution" = TRUE
                  )
                ORDER BY entitlement."PurchaseId", entitlement."NoteId", entitlement."CreatedAtUtc" DESC;

                INSERT INTO "SolutionEntitlements"
                    ("Id", "PurchaseId", "NoteId", "ExpiresAtUtc", "Revoked", "CreatedAtUtc")
                SELECT gen_random_uuid(), entitlement."PurchaseId", package_note."NoteId",
                       entitlement."ExpiresAtUtc", FALSE, entitlement."CreatedAtUtc"
                FROM "PackageEntitlements" AS entitlement
                JOIN "Purchases" AS purchase ON purchase."Id" = entitlement."PurchaseId"
                JOIN "PackageNotes" AS package_note ON package_note."PackageId" = entitlement."PackageId"
                JOIN "Notes" AS note ON note."Id" = package_note."NoteId"
                WHERE purchase."Status" = 1
                  AND entitlement."ExpiresAtUtc" > now()
                  AND note."IsPreviousYearQuestion" = TRUE
                  AND EXISTS (
                      SELECT 1
                      FROM "NoteAttachments" AS attachment
                      WHERE attachment."NoteId" = note."Id"
                        AND attachment."IsSolution" = TRUE
                  )
                  AND NOT EXISTS (
                      SELECT 1
                      FROM "SolutionEntitlements" AS existing
                      WHERE existing."PurchaseId" = entitlement."PurchaseId"
                        AND existing."NoteId" = package_note."NoteId"
                  );
                """);

            migrationBuilder.AddCheckConstraint(
                name: "CK_Notes_SolutionPrice",
                table: "Notes",
                sql: "\"SolutionPrice\" >= 0");

            migrationBuilder.CreateIndex(
                name: "IX_SolutionEntitlements_NoteId",
                table: "SolutionEntitlements",
                column: "NoteId");

            migrationBuilder.CreateIndex(
                name: "IX_SolutionEntitlements_PurchaseId_NoteId",
                table: "SolutionEntitlements",
                columns: new[] { "PurchaseId", "NoteId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SolutionEntitlements");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Notes_SolutionPrice",
                table: "Notes");

            migrationBuilder.DropColumn(
                name: "IsSolutionPurchase",
                table: "Purchases");

            migrationBuilder.DropColumn(
                name: "SolutionPrice",
                table: "Notes");

            migrationBuilder.DropColumn(
                name: "SolutionVideoUrl",
                table: "Notes");
        }
    }
}
