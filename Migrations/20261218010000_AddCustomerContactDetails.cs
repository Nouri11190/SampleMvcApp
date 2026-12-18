using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using SampleMvcApp.Data;

#nullable disable

namespace SampleMvcApp.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261218010000_AddCustomerContactDetails")]
public sealed class AddCustomerContactDetails : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "Phone", table: "CustomerAccounts",
            type: "character varying(32)", maxLength: 32, nullable: false, defaultValue: "");

        migrationBuilder.AddColumn<string>(
            name: "CompanyName", table: "CustomerAccounts",
            type: "character varying(160)", maxLength: 160, nullable: false, defaultValue: "");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "Phone", table: "CustomerAccounts");
        migrationBuilder.DropColumn(name: "CompanyName", table: "CustomerAccounts");
    }
}