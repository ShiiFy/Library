using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Library.Fines.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddFineSettlement : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "PaidAtUtc",
                table: "fines",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SettlementPaymentId",
                table: "fines",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_fines_SettlementPaymentId",
                table: "fines",
                column: "SettlementPaymentId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_fines_SettlementPaymentId",
                table: "fines");

            migrationBuilder.DropColumn(
                name: "PaidAtUtc",
                table: "fines");

            migrationBuilder.DropColumn(
                name: "SettlementPaymentId",
                table: "fines");
        }
    }
}
