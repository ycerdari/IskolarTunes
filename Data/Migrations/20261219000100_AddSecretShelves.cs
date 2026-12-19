using Microsoft.EntityFrameworkCore.Migrations;

namespace IskolarTunes.Data.Migrations;

public sealed partial class AddSecretShelves : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "SecretShelves",
            columns: table => new
            {
                UserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                Revision = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Document = table.Column<string>(type: "nvarchar(max)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_SecretShelves", x => x.UserId);
                table.ForeignKey("FK_SecretShelves_AspNetUsers_UserId", x => x.UserId,
                    "AspNetUsers", "Id", onDelete: ReferentialAction.Cascade);
            });
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropTable(name: "SecretShelves");
}
