using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IskolarTunes.Data.Migrations;

/// <inheritdoc />
public partial class _20261213095313_AddPlayerPhasesSixToTen : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Lyrics",
            columns: table => new
            {
                TrackId = table.Column<int>(type: "int", nullable: false),
                Revision = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                InstrumentalId = table.Column<int>(type: "int", nullable: true),
                InstrumentalVersion = table.Column<string>(type: "nvarchar(max)", nullable: true),
                AllowOffline = table.Column<bool>(type: "bit", nullable: false),
                AudioVersion = table.Column<string>(type: "nvarchar(max)", nullable: false),
                Text = table.Column<string>(type: "nvarchar(max)", maxLength: 32000, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Lyrics", x => x.TrackId);
                table.ForeignKey(
                    name: "FK_Lyrics_Tracks_TrackId",
                    column: x => x.TrackId,
                    principalTable: "Tracks",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "PlaybackBookmarks",
            columns: table => new
            {
                UserId = table.Column<string>(type: "nvarchar(450)", nullable: false),
                Revision = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Queue = table.Column<string>(type: "nvarchar(800)", maxLength: 800, nullable: false),
                TrackId = table.Column<int>(type: "int", nullable: false),
                Seconds = table.Column<double>(type: "float", nullable: false),
                UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PlaybackBookmarks", x => x.UserId);
                table.ForeignKey(
                    name: "FK_PlaybackBookmarks_AspNetUsers_UserId",
                    column: x => x.UserId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "PlaylistGuests",
            columns: table => new
            {
                Id = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                PlaylistId = table.Column<int>(type: "int", nullable: false),
                UserId = table.Column<string>(type: "nvarchar(450)", nullable: true),
                CanEdit = table.Column<bool>(type: "bit", nullable: false),
                InviteHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                ExpiresAt = table.Column<DateTime>(type: "datetime2", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PlaylistGuests", x => x.Id);
                table.ForeignKey(
                    name: "FK_PlaylistGuests_AspNetUsers_UserId",
                    column: x => x.UserId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id");
                table.ForeignKey(
                    name: "FK_PlaylistGuests_Playlists_PlaylistId",
                    column: x => x.PlaylistId,
                    principalTable: "Playlists",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "SmartMixes",
            columns: table => new
            {
                Id = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                OwnerId = table.Column<string>(type: "nvarchar(450)", nullable: false),
                Name = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: true),
                Genre = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                Artist = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                College = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: true),
                From = table.Column<DateOnly>(type: "date", nullable: true),
                Until = table.Column<DateOnly>(type: "date", nullable: true),
                Unplayed = table.Column<bool>(type: "bit", nullable: false),
                Revision = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_SmartMixes", x => x.Id);
                table.ForeignKey(
                    name: "FK_SmartMixes_AspNetUsers_OwnerId",
                    column: x => x.OwnerId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_PlaylistGuests_InviteHash",
            table: "PlaylistGuests",
            column: "InviteHash",
            unique: true,
            filter: "[InviteHash] IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_PlaylistGuests_PlaylistId_UserId",
            table: "PlaylistGuests",
            columns: new[] { "PlaylistId", "UserId" },
            unique: true,
            filter: "[UserId] IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_PlaylistGuests_UserId",
            table: "PlaylistGuests",
            column: "UserId");

        migrationBuilder.CreateIndex(
            name: "IX_SmartMixes_OwnerId",
            table: "SmartMixes",
            column: "OwnerId");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "Lyrics");

        migrationBuilder.DropTable(
            name: "PlaybackBookmarks");

        migrationBuilder.DropTable(
            name: "PlaylistGuests");

        migrationBuilder.DropTable(
            name: "SmartMixes");
    }
}
