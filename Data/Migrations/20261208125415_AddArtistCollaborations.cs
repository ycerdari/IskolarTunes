using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IskolarTunes.Data.Migrations;

/// <inheritdoc />
public partial class _20261208125415_AddArtistCollaborations : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "CollaborationRequests",
            columns: table => new
            {
                Id = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                OwnerId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                Role = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                Genre = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                ProjectType = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                Status = table.Column<int>(type: "int", nullable: false),
                CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CollaborationRequests", x => x.Id);
                table.ForeignKey(
                    name: "FK_CollaborationRequests_AspNetUsers_OwnerId",
                    column: x => x.OwnerId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "CollaborationApplications",
            columns: table => new
            {
                RequestId = table.Column<int>(type: "int", nullable: false),
                ApplicantId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                Status = table.Column<int>(type: "int", nullable: false),
                CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CollaborationApplications", x => new { x.RequestId, x.ApplicantId });
                table.ForeignKey(
                    name: "FK_CollaborationApplications_AspNetUsers_ApplicantId",
                    column: x => x.ApplicantId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id");
                table.ForeignKey(
                    name: "FK_CollaborationApplications_CollaborationRequests_RequestId",
                    column: x => x.RequestId,
                    principalTable: "CollaborationRequests",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_CollaborationApplications_ApplicantId",
            table: "CollaborationApplications",
            column: "ApplicantId");

        migrationBuilder.CreateIndex(
            name: "IX_CollaborationRequests_OwnerId",
            table: "CollaborationRequests",
            column: "OwnerId");

        migrationBuilder.CreateIndex(
            name: "IX_CollaborationRequests_Status_CreatedAt",
            table: "CollaborationRequests",
            columns: new[] { "Status", "CreatedAt" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "CollaborationApplications");

        migrationBuilder.DropTable(
            name: "CollaborationRequests");
    }
}
