using Library.Donations.Api.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Library.Donations.Api.Migrations
{
    [DbContext(typeof(DonationsDbContext))]
    [Migration("20261112230000_DemandRequester")]
    public class DemandRequester : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder) =>
            migrationBuilder.AddColumn<Guid>("RequesterId", "book_demands", nullable: true);
        protected override void Down(MigrationBuilder migrationBuilder) =>
            migrationBuilder.DropColumn("RequesterId", "book_demands");
    }
}
