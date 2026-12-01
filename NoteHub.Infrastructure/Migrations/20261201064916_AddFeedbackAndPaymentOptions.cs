using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NoteHub.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddFeedbackAndPaymentOptions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "BaseAmount",
                table: "Purchases",
                type: "numeric(10,2)",
                precision: 10,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "PaymentMethod",
                table: "Purchases",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Razorpay");

            migrationBuilder.AddColumn<string>(
                name: "PaymentReference",
                table: "Purchases",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "PlatformFee",
                table: "Purchases",
                type: "numeric(10,2)",
                precision: 10,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.CreateTable(
                name: "Feedback",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Category = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Message = table.Column<string>(type: "character varying(3000)", maxLength: 3000, nullable: false),
                    Email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Feedback", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Feedback_CreatedAtUtc",
                table: "Feedback",
                column: "CreatedAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_Feedback_Status",
                table: "Feedback",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_Purchases_PaymentReference",
                table: "Purchases",
                column: "PaymentReference",
                unique: true,
                filter: "\"PaymentReference\" IS NOT NULL");

            migrationBuilder.Sql("""
                UPDATE "Purchases"
                SET "BaseAmount" = "Amount"
                WHERE "BaseAmount" = 0;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Feedback");

            migrationBuilder.DropIndex(
                name: "IX_Purchases_PaymentReference",
                table: "Purchases");

            migrationBuilder.DropColumn(
                name: "BaseAmount",
                table: "Purchases");

            migrationBuilder.DropColumn(
                name: "PaymentMethod",
                table: "Purchases");

            migrationBuilder.DropColumn(
                name: "PaymentReference",
                table: "Purchases");

            migrationBuilder.DropColumn(
                name: "PlatformFee",
                table: "Purchases");
        }
    }
}
