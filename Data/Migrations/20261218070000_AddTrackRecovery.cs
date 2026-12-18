using Microsoft.EntityFrameworkCore.Migrations;

namespace IskolarTunes.Data.Migrations;

public sealed partial class AddTrackRecovery : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTime>("OwnerDeletedAt", "Tracks", type: "datetime2", nullable: true);
        migrationBuilder.CreateTable(
            name: "TrackMediaRemovals",
            columns: table => new
            {
                Id = table.Column<int>(type: "int", nullable: false).Annotation("SqlServer:Identity", "1, 1"),
                OwnerId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                AudioName = table.Column<string>(type: "nvarchar(max)", nullable: false),
                CoverName = table.Column<string>(type: "nvarchar(max)", nullable: true)
            },
            constraints: table => table.PrimaryKey("PK_TrackMediaRemovals", x => x.Id));
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            IF EXISTS (SELECT 1 FROM Tracks WHERE OwnerDeletedAt IS NOT NULL)
               OR EXISTS (SELECT 1 FROM TrackMediaRemovals)
                THROW 51000, 'Resolve artist trash and pending media cleanup before reverting track recovery.', 1;
            """);
        migrationBuilder.DropTable("TrackMediaRemovals");
        migrationBuilder.DropColumn("OwnerDeletedAt", "Tracks");
    }
}
