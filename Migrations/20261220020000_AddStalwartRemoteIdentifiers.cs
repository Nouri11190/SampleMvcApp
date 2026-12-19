using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using SampleMvcApp.Data;

#nullable disable

namespace SampleMvcApp.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261220020000_AddStalwartRemoteIdentifiers")]
public sealed class AddStalwartRemoteIdentifiers : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "StalwartDomainId", table: "HostedDomains",
            type: "character varying(128)", maxLength: 128, nullable: true);
        migrationBuilder.AddColumn<string>(
            name: "ProvisioningError", table: "HostedDomains",
            type: "character varying(500)", maxLength: 500, nullable: true);
        migrationBuilder.AddColumn<string>(
            name: "StalwartAccountId", table: "Mailboxes",
            type: "character varying(128)", maxLength: 128, nullable: true);
        migrationBuilder.AddColumn<string>(
            name: "ProvisioningError", table: "Mailboxes",
            type: "character varying(500)", maxLength: 500, nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "StalwartDomainId", table: "HostedDomains");
        migrationBuilder.DropColumn(name: "ProvisioningError", table: "HostedDomains");
        migrationBuilder.DropColumn(name: "StalwartAccountId", table: "Mailboxes");
        migrationBuilder.DropColumn(name: "ProvisioningError", table: "Mailboxes");
    }
}
