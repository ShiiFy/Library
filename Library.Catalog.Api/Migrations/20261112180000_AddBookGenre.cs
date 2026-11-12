using Library.Catalog.Api.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Library.Catalog.Api.Migrations;

[DbContext(typeof(CatalogDbContext))]
[Migration("20261112180000_AddBookGenre")]
public class AddBookGenre : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "Genre",
            table: "books",
            type: "character varying(80)",
            maxLength: 80,
            nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "Genre", table: "books");
    }
}
