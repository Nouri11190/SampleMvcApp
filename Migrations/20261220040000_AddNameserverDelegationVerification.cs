using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using SampleMvcApp.Data;

#nullable disable

namespace SampleMvcApp.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261220040000_AddNameserverDelegationVerification")]
public sealed class AddNameserverDelegationVerification : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "NameserverDelegationVerifiedAt",
            table: "HostedDomains",
            type: "timestamp with time zone",
            nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "NameserverDelegationVerifiedAt",
            table: "HostedDomains");
    }
}
