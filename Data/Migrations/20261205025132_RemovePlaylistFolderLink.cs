using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IskolarTunes.Data.Migrations;

/// <inheritdoc />
public partial class _20261205025132_RemovePlaylistFolderLink : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_Playlists_Folders_FolderId",
            table: "Playlists");

        migrationBuilder.DropIndex(
            name: "IX_Playlists_FolderId",
            table: "Playlists");

        migrationBuilder.DropColumn(
            name: "FolderId",
            table: "Playlists");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "FolderId",
            table: "Playlists",
            type: "int",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_Playlists_FolderId",
            table: "Playlists",
            column: "FolderId");

        migrationBuilder.AddForeignKey(
            name: "FK_Playlists_Folders_FolderId",
            table: "Playlists",
            column: "FolderId",
            principalTable: "Folders",
            principalColumn: "Id");
    }
}
