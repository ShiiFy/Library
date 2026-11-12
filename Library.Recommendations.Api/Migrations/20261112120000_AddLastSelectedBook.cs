using Library.Recommendations.Api.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Library.Recommendations.Api.Migrations;

[DbContext(typeof(RecommendationsDbContext))]
[Migration("20261112120000_AddLastSelectedBook")]
public class AddLastSelectedBook : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "LastSelectedBookId",
            table: "reader_preferences",
            type: "uuid",
            nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "LastSelectedBookId", table: "reader_preferences");
    }
}
