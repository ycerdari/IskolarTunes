using System;
using IskolarTunes.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IskolarTunes.Data.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261217230300_AddDedicationScrapbook")]
public sealed class AddDedicationScrapbook : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(name: "PaperTemplate", table: "Dedications", type: "nvarchar(24)", maxLength: 24, nullable: false, defaultValue: "notebook");
        migrationBuilder.AddColumn<string>(name: "PaperColor", table: "Dedications", type: "nvarchar(24)", maxLength: 24, nullable: false, defaultValue: "cream");
        migrationBuilder.AddColumn<string>(name: "Handwriting", table: "Dedications", type: "nvarchar(24)", maxLength: 24, nullable: false, defaultValue: "diary");
        migrationBuilder.AddColumn<string>(name: "Sticker", table: "Dedications", type: "nvarchar(24)", maxLength: 24, nullable: false, defaultValue: "heart");
        migrationBuilder.AddColumn<string>(name: "Privacy", table: "Dedications", type: "nvarchar(12)", maxLength: 12, nullable: false, defaultValue: "Public");
        migrationBuilder.AddColumn<bool>(name: "IsArchived", table: "Dedications", type: "bit", nullable: false, defaultValue: false);
        migrationBuilder.AddColumn<DateTime>(name: "OwnerDeletedAt", table: "Dedications", type: "datetime2", nullable: true);
        migrationBuilder.AddColumn<DateTime>(name: "UpdatedAt", table: "Dedications", type: "datetime2", nullable: true);
        migrationBuilder.AddColumn<string>(name: "ShareToken", table: "Dedications", type: "nvarchar(32)", maxLength: 32, nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "PaperTemplate", table: "Dedications");
        migrationBuilder.DropColumn(name: "PaperColor", table: "Dedications");
        migrationBuilder.DropColumn(name: "Handwriting", table: "Dedications");
        migrationBuilder.DropColumn(name: "Sticker", table: "Dedications");
        migrationBuilder.DropColumn(name: "Privacy", table: "Dedications");
        migrationBuilder.DropColumn(name: "IsArchived", table: "Dedications");
        migrationBuilder.DropColumn(name: "OwnerDeletedAt", table: "Dedications");
        migrationBuilder.DropColumn(name: "UpdatedAt", table: "Dedications");
        migrationBuilder.DropColumn(name: "ShareToken", table: "Dedications");
    }
}
