using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using UniFind.Data;

#nullable disable

namespace UniFind.Data.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261227210000_AddHighTrafficIndexes")]
public partial class AddHighTrafficIndexes : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateIndex(
            name: "IX_ChatMessages_ThreadId_SentAt",
            table: "ChatMessages",
            columns: new[] { "ThreadId", "SentAt" });

        migrationBuilder.CreateIndex(
            name: "IX_ChatMessages_ThreadId_ReadAt_SenderId",
            table: "ChatMessages",
            columns: new[] { "ThreadId", "ReadAt", "SenderId" });

        migrationBuilder.CreateIndex(
            name: "IX_ItemReports_Type_CategoryId_Status_ReporterId",
            table: "ItemReports",
            columns: new[] { "Type", "CategoryId", "Status", "ReporterId" });

        migrationBuilder.CreateIndex(
            name: "IX_MatchSuggestions_FoundReportId_IsDismissed",
            table: "MatchSuggestions",
            columns: new[] { "FoundReportId", "IsDismissed" });

        migrationBuilder.CreateIndex(
            name: "IX_MatchSuggestions_LostReportId_IsDismissed_Score",
            table: "MatchSuggestions",
            columns: new[] { "LostReportId", "IsDismissed", "Score" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(name: "IX_ChatMessages_ThreadId_SentAt", table: "ChatMessages");
        migrationBuilder.DropIndex(name: "IX_ChatMessages_ThreadId_ReadAt_SenderId", table: "ChatMessages");
        migrationBuilder.DropIndex(name: "IX_ItemReports_Type_CategoryId_Status_ReporterId", table: "ItemReports");
        migrationBuilder.DropIndex(name: "IX_MatchSuggestions_FoundReportId_IsDismissed", table: "MatchSuggestions");
        migrationBuilder.DropIndex(name: "IX_MatchSuggestions_LostReportId_IsDismissed_Score", table: "MatchSuggestions");
    }
}
