using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IskolarTunes.Data.Migrations;

/// <inheritdoc />
public partial class _20261218090000_DedicationIntegrity : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "RecipientUserId",
            table: "Dedications",
            type: "nvarchar(450)",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "DedicationCode",
            table: "AspNetUsers",
            type: "uniqueidentifier",
            nullable: false,
            defaultValueSql: "NEWID()");

        migrationBuilder.CreateTable(
            name: "DedicationPreferences",
            columns: table => new
            {
                Id = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                ViewerId = table.Column<string>(type: "nvarchar(450)", nullable: false),
                SenderId = table.Column<string>(type: "nvarchar(450)", nullable: false),
                SourceNoteId = table.Column<int>(type: "int", nullable: false),
                Blocked = table.Column<bool>(type: "bit", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_DedicationPreferences", x => x.Id);
                table.ForeignKey(
                    name: "FK_DedicationPreferences_AspNetUsers_SenderId",
                    column: x => x.SenderId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id");
                table.ForeignKey(
                    name: "FK_DedicationPreferences_AspNetUsers_ViewerId",
                    column: x => x.ViewerId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_Dedications_RecipientUserId_CreatedAt",
            table: "Dedications",
            columns: new[] { "RecipientUserId", "CreatedAt" });

        migrationBuilder.CreateIndex(
            name: "IX_AspNetUsers_DedicationCode",
            table: "AspNetUsers",
            column: "DedicationCode",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_DedicationPreferences_SenderId",
            table: "DedicationPreferences",
            column: "SenderId");

        migrationBuilder.CreateIndex(
            name: "IX_DedicationPreferences_ViewerId_SenderId",
            table: "DedicationPreferences",
            columns: new[] { "ViewerId", "SenderId" },
            unique: true);

        migrationBuilder.AddForeignKey(
            name: "FK_Dedications_AspNetUsers_RecipientUserId",
            table: "Dedications",
            column: "RecipientUserId",
            principalTable: "AspNetUsers",
            principalColumn: "Id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            IF EXISTS (SELECT 1 FROM DedicationPreferences)
                OR EXISTS (SELECT 1 FROM Dedications WHERE RecipientUserId IS NOT NULL)
                THROW 51000, 'Cannot discard existing dedication deliveries or safety preferences.', 1;
            """);
        migrationBuilder.DropForeignKey(
            name: "FK_Dedications_AspNetUsers_RecipientUserId",
            table: "Dedications");

        migrationBuilder.DropTable(
            name: "DedicationPreferences");

        migrationBuilder.DropIndex(
            name: "IX_Dedications_RecipientUserId_CreatedAt",
            table: "Dedications");

        migrationBuilder.DropIndex(
            name: "IX_AspNetUsers_DedicationCode",
            table: "AspNetUsers");

        migrationBuilder.DropColumn(
            name: "RecipientUserId",
            table: "Dedications");

        migrationBuilder.DropColumn(
            name: "DedicationCode",
            table: "AspNetUsers");
    }
}
