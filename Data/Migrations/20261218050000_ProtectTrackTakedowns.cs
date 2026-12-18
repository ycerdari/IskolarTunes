using Microsoft.EntityFrameworkCore.Migrations;

namespace IskolarTunes.Data.Migrations;

public sealed partial class ProtectTrackTakedowns : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>("ActiveTakedownReportId", "Tracks", type: "int", nullable: true);
        migrationBuilder.AddColumn<DateTime>("ResolvedAt", "TakedownReports", type: "datetime2", nullable: true);
        migrationBuilder.AddColumn<string>("ResolvedById", "TakedownReports", type: "nvarchar(450)", maxLength: 450, nullable: true);
        migrationBuilder.AddColumn<string>("DecisionNote", "TakedownReports", type: "nvarchar(120)", maxLength: 120, nullable: true);
        migrationBuilder.AddColumn<DateTime>("RestoredAt", "TakedownReports", type: "datetime2", nullable: true);
        migrationBuilder.AddColumn<string>("RestoredById", "TakedownReports", type: "nvarchar(450)", maxLength: 450, nullable: true);
        migrationBuilder.AddColumn<string>("RestorationNote", "TakedownReports", type: "nvarchar(120)", maxLength: 120, nullable: true);

        // Legacy reports have no resolution timestamps. Retain one reference
        // per affected track without inventing an administrator or decision date.
        migrationBuilder.Sql("""
            UPDATE t SET ActiveTakedownReportId = r.ReportId, Visibility = 2
            FROM Tracks AS t
            JOIN (SELECT TrackId, MAX(Id) AS ReportId FROM TakedownReports
                  WHERE Status = 1 GROUP BY TrackId) AS r ON t.Id = r.TrackId
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn("ActiveTakedownReportId", "Tracks");
        migrationBuilder.DropColumn("ResolvedAt", "TakedownReports");
        migrationBuilder.DropColumn("ResolvedById", "TakedownReports");
        migrationBuilder.DropColumn("DecisionNote", "TakedownReports");
        migrationBuilder.DropColumn("RestoredAt", "TakedownReports");
        migrationBuilder.DropColumn("RestoredById", "TakedownReports");
        migrationBuilder.DropColumn("RestorationNote", "TakedownReports");
    }
}
