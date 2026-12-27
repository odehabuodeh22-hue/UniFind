using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using UniFind.Data;

#nullable disable

namespace UniFind.Data.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261229000000_AddMessageDelivery")]
public partial class AddMessageDelivery : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.AddColumn<DateTime>(name: "DeliveredAt", table: "ChatMessages", type: "datetime2", nullable: true);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropColumn(name: "DeliveredAt", table: "ChatMessages");
}
