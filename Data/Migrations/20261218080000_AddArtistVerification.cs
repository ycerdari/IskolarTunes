using Microsoft.EntityFrameworkCore.Migrations;

namespace IskolarTunes.Data.Migrations;

public sealed partial class AddArtistVerification : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>("Contribution", "ArtistProfiles", type: "nvarchar(500)", maxLength: 500, nullable: true);
        migrationBuilder.AddColumn<DateTime>("ReviewedAt", "ArtistProfiles", type: "datetime2", nullable: true);
        migrationBuilder.AddColumn<string>("ReviewedById", "ArtistProfiles", type: "nvarchar(450)", maxLength: 450, nullable: true);
        migrationBuilder.AddColumn<string>("SampleUrl", "ArtistProfiles", type: "nvarchar(1000)", maxLength: 1000, nullable: true);
        migrationBuilder.AddColumn<Guid>("SubmissionId", "ArtistProfiles", type: "uniqueidentifier", nullable: true);
        migrationBuilder.AddColumn<DateTime>("SubmittedAt", "ArtistProfiles", type: "datetime2", nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            IF EXISTS (SELECT 1 FROM ArtistProfiles WHERE SubmissionId IS NOT NULL
                OR ReviewedAt IS NOT NULL OR SampleUrl IS NOT NULL OR Contribution IS NOT NULL OR Status = 4)
                THROW 51000, 'Preserve artist applications and resolve removed roles before reverting artist verification.', 1;
            """);
        migrationBuilder.DropColumn("Contribution", "ArtistProfiles");
        migrationBuilder.DropColumn("ReviewedAt", "ArtistProfiles");
        migrationBuilder.DropColumn("ReviewedById", "ArtistProfiles");
        migrationBuilder.DropColumn("SampleUrl", "ArtistProfiles");
        migrationBuilder.DropColumn("SubmissionId", "ArtistProfiles");
        migrationBuilder.DropColumn("SubmittedAt", "ArtistProfiles");
    }
}
