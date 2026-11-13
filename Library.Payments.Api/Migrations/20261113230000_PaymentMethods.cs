using Library.Payments.Api.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
namespace Library.Payments.Api.Migrations
{
    [DbContext(typeof(PaymentsDbContext))]
    [Migration("20261113230000_PaymentMethods")]
    public class PaymentMethods : Migration
    {
        protected override void Up(MigrationBuilder m)
        {
            m.AddColumn<string>("Method", "payments", nullable: false, defaultValue: "Legacy");
            m.DropIndex("IX_payments_FineId", "payments");
            m.CreateIndex("IX_payments_FineId", "payments", "FineId", unique: true, filter: "\"Status\" <> 'Rejected'");
        }
        protected override void Down(MigrationBuilder m)
        {
            m.DropIndex("IX_payments_FineId", "payments");
            m.DropColumn("Method", "payments");
            m.CreateIndex("IX_payments_FineId", "payments", "FineId", unique: true);
        }
    }
}
