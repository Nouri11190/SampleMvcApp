using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using SampleMvcApp.Data;

#nullable disable

namespace SampleMvcApp.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261218020000_AddDomainDnsAndExpiry")]
public sealed class AddDomainDnsAndExpiry : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "DnsStatus", table: "HostedDomains",
            type: "character varying(32)", maxLength: 32, nullable: false, defaultValue: "NotChecked");
        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "ExpiresAt", table: "HostedDomains",
            type: "timestamp with time zone", nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "DnsStatus", table: "HostedDomains");
        migrationBuilder.DropColumn(name: "ExpiresAt", table: "HostedDomains");
    }
}