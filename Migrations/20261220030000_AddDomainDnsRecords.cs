using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using SampleMvcApp.Data;

#nullable disable

namespace SampleMvcApp.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261220030000_AddDomainDnsRecords")]
public sealed class AddDomainDnsRecords : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "DomainDnsRecords",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                HostedDomainId = table.Column<Guid>(type: "uuid", nullable: false),
                Name = table.Column<string>(type: "character varying(253)", maxLength: 253, nullable: false),
                Type = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                Value = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: false),
                TtlSeconds = table.Column<int>(type: "integer", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_DomainDnsRecords", x => x.Id);
                table.ForeignKey(
                    name: "FK_DomainDnsRecords_HostedDomains_HostedDomainId",
                    column: x => x.HostedDomainId,
                    principalTable: "HostedDomains",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_DomainDnsRecords_HostedDomainId_Name_Type",
            table: "DomainDnsRecords",
            columns: new[] { "HostedDomainId", "Name", "Type" },
            unique: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "DomainDnsRecords");
    }
}
