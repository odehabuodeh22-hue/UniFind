using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using UniFind.Data;

#nullable disable

namespace UniFind.Data.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261228000000_AddPendingCodes")]
public partial class AddPendingCodes : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "PendingCodes",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Purpose = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                Email = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                CodeHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                Payload = table.Column<string>(type: "nvarchar(max)", nullable: false),
                HourBucket = table.Column<int>(type: "int", nullable: false),
                Slot = table.Column<int>(type: "int", nullable: false),
                Attempts = table.Column<int>(type: "int", nullable: false),
                ExpiresAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                ConsumedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
            },
            constraints: table => table.PrimaryKey("PK_PendingCodes", x => x.Id));

        migrationBuilder.CreateIndex(name: "IX_PendingCodes_Email_Purpose_HourBucket_Slot", table: "PendingCodes",
            columns: new[] { "Email", "Purpose", "HourBucket", "Slot" }, unique: true);
        migrationBuilder.CreateIndex(name: "IX_PendingCodes_ExpiresAt", table: "PendingCodes", column: "ExpiresAt");
    }

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.DropTable(name: "PendingCodes");
}
