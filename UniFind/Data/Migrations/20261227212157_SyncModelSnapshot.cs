using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UniFind.Data.Migrations;

/// <inheritdoc />
public partial class _20261227212157_SyncModelSnapshot : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_MatchSuggestions_FoundReportId",
            table: "MatchSuggestions");

        migrationBuilder.DropIndex(
            name: "IX_ChatMessages_ThreadId",
            table: "ChatMessages");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateIndex(
            name: "IX_MatchSuggestions_FoundReportId",
            table: "MatchSuggestions",
            column: "FoundReportId");

        migrationBuilder.CreateIndex(
            name: "IX_ChatMessages_ThreadId",
            table: "ChatMessages",
            column: "ThreadId");
    }
}
