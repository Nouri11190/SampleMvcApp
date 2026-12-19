using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using SampleMvcApp.Data;

#nullable disable

namespace SampleMvcApp.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261220010000_AddDomainOwnershipChallenges")]
public sealed class AddDomainOwnershipChallenges : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "OwnershipChallenge", table: "HostedDomains",
            type: "character varying(128)", maxLength: 128, nullable: true);
        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "OwnershipChallengeExpiresAt", table: "HostedDomains",
            type: "timestamp with time zone", nullable: true);
        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "OwnershipVerifiedAt", table: "HostedDomains",
            type: "timestamp with time zone", nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "OwnershipChallenge", table: "HostedDomains");
        migrationBuilder.DropColumn(name: "OwnershipChallengeExpiresAt", table: "HostedDomains");
        migrationBuilder.DropColumn(name: "OwnershipVerifiedAt", table: "HostedDomains");
    }
}
