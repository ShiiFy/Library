using Library.Donations.Api.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Library.Donations.Api.Migrations
{
    [DbContext(typeof(DonationsDbContext))]
    [Migration("20261112220000_DemandModeration")]
    public class DemandModeration : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder) =>
            migrationBuilder.AddColumn<bool>("PendingReview", "book_demands", nullable: false, defaultValue: false);
        protected override void Down(MigrationBuilder migrationBuilder) =>
            migrationBuilder.DropColumn("PendingReview", "book_demands");
    }
}
