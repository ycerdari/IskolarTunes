using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IskolarTunes.Data.Migrations;

/// <inheritdoc />
public partial class _20261204120011_AddFollows : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Follows",
            columns: table => new
            {
                UserId = table.Column<string>(type: "nvarchar(450)", nullable: false),
                ArtistProfileId = table.Column<int>(type: "int", nullable: false),
                CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Follows", x => new { x.UserId, x.ArtistProfileId });
                table.ForeignKey(
                    name: "FK_Follows_ArtistProfiles_ArtistProfileId",
                    column: x => x.ArtistProfileId,
                    principalTable: "ArtistProfiles",
                    principalColumn: "Id");
                table.ForeignKey(
                    name: "FK_Follows_AspNetUsers_UserId",
                    column: x => x.UserId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_Follows_ArtistProfileId",
            table: "Follows",
            column: "ArtistProfileId");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "Follows");
    }
}
