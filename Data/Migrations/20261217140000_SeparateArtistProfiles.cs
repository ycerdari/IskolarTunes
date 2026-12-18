using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IskolarTunes.Data.Migrations;

public partial class _20261217140000_SeparateArtistProfiles : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>("Bio", "ArtistProfiles", type: "nvarchar(500)", maxLength: 500, nullable: true);
        migrationBuilder.AddColumn<string>("College", "ArtistProfiles", type: "nvarchar(100)", maxLength: 100, nullable: true);
        migrationBuilder.AddColumn<string>("LinksJson", "ArtistProfiles", type: "nvarchar(max)", nullable: true);
        migrationBuilder.AddColumn<int>("PickReleaseId", "ArtistProfiles", type: "int", nullable: true);

        // Carry over only information already displayed publicly by approved artists.
        // ProfileField.College = 2, ProfileField.Bio = 16, ArtistStatus.Approved = 1.
        migrationBuilder.Sql("""
            UPDATE artist
            SET College = CASE WHEN (u.PublicFields & 2) = 2 THEN LEFT(u.College, 100) END,
                Bio = CASE WHEN (u.PublicFields & 16) = 16 THEN LEFT(u.Bio, 500) END,
                LinksJson = (SELECT TOP (5) l.Platform, l.Label, l.Value, l.IsPublic
                             FROM UserSocialLinks l WHERE l.UserId = u.Id AND l.IsPublic = 1
                             ORDER BY l.Id FOR JSON PATH)
            FROM ArtistProfiles artist
            JOIN AspNetUsers u ON artist.UserId = u.Id
            WHERE artist.Status = 1 AND u.AdminSuspendedAt IS NULL AND u.AdminArchivedAt IS NULL
              AND NOT EXISTS (SELECT 1 FROM UserSettings s WHERE s.UserId = u.Id AND s.[Key] = 'vis' AND s.Value = '1')
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn("Bio", "ArtistProfiles");
        migrationBuilder.DropColumn("College", "ArtistProfiles");
        migrationBuilder.DropColumn("LinksJson", "ArtistProfiles");
        migrationBuilder.DropColumn("PickReleaseId", "ArtistProfiles");
    }
}
