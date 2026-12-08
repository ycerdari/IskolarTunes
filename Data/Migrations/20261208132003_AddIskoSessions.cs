using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IskolarTunes.Data.Migrations;

/// <inheritdoc />
public partial class _20261208132003_AddIskoSessions : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "IskoSessions",
            columns: table => new
            {
                Id = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                Title = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                EventType = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                EventDay = table.Column<DateOnly>(type: "date", nullable: false),
                ApplyUntil = table.Column<DateOnly>(type: "date", nullable: false),
                Closed = table.Column<bool>(type: "bit", nullable: false),
                CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_IskoSessions", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "SessionAuditions",
            columns: table => new
            {
                SessionId = table.Column<int>(type: "int", nullable: false),
                ArtistId = table.Column<string>(type: "nvarchar(450)", nullable: false),
                TrackId = table.Column<int>(type: "int", nullable: false),
                Status = table.Column<int>(type: "int", nullable: false),
                CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_SessionAuditions", x => new { x.SessionId, x.ArtistId });
                table.ForeignKey(
                    name: "FK_SessionAuditions_AspNetUsers_ArtistId",
                    column: x => x.ArtistId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_SessionAuditions_IskoSessions_SessionId",
                    column: x => x.SessionId,
                    principalTable: "IskoSessions",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_IskoSessions_Closed_ApplyUntil",
            table: "IskoSessions",
            columns: new[] { "Closed", "ApplyUntil" });

        migrationBuilder.CreateIndex(
            name: "IX_SessionAuditions_ArtistId",
            table: "SessionAuditions",
            column: "ArtistId");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "SessionAuditions");

        migrationBuilder.DropTable(
            name: "IskoSessions");
    }
}
