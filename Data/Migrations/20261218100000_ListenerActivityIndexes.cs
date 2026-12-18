using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IskolarTunes.Data.Migrations;

/// <inheritdoc />
public partial class _20261218100000_ListenerActivityIndexes : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_TrackPlays_UserId",
            table: "TrackPlays");

        migrationBuilder.CreateIndex(
            name: "IX_TrackPlays_UserId_PlayedAt_TrackId",
            table: "TrackPlays",
            columns: new[] { "UserId", "PlayedAt", "TrackId" },
            descending: new[] { false, true, false });

        migrationBuilder.CreateIndex(
            name: "IX_TrackLikes_UserId_LikedAt_TrackId",
            table: "TrackLikes",
            columns: new[] { "UserId", "LikedAt", "TrackId" },
            descending: new[] { false, true, false });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_TrackPlays_UserId_PlayedAt_TrackId",
            table: "TrackPlays");

        migrationBuilder.DropIndex(
            name: "IX_TrackLikes_UserId_LikedAt_TrackId",
            table: "TrackLikes");

        migrationBuilder.CreateIndex(
            name: "IX_TrackPlays_UserId",
            table: "TrackPlays",
            column: "UserId");
    }
}
