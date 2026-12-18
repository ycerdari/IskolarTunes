using Microsoft.EntityFrameworkCore.Migrations;

namespace IskolarTunes.Data.Migrations;

public sealed partial class AddAdminAuditHistory : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "AdminAuditEntries",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false).Annotation("SqlServer:Identity", "1, 1"),
                OccurredUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                Action = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                ActorId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                Reason = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                RelatedId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                TargetId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                TargetType = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
            },
            constraints: table => table.PrimaryKey("PK_AdminAuditEntries", x => x.Id));
        migrationBuilder.CreateIndex("IX_AdminAuditEntries_ActorId", "AdminAuditEntries", "ActorId");
        migrationBuilder.CreateIndex("IX_AdminAuditEntries_Action", "AdminAuditEntries", "Action");
        migrationBuilder.CreateIndex("IX_AdminAuditEntries_OccurredUtc_Id", "AdminAuditEntries", new[] { "OccurredUtc", "Id" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable("AdminAuditEntries");
    }
}
