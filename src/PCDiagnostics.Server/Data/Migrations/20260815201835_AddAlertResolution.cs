using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PCDiagnostics.Server.Migrations
{
    /// <inheritdoc />
    public partial class AddAlertResolution : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ResolvedAt",
                table: "AlertEvents",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ResolvedByName",
                table: "AlertEvents",
                type: "TEXT",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ResolvedAt",
                table: "AlertEvents");

            migrationBuilder.DropColumn(
                name: "ResolvedByName",
                table: "AlertEvents");
        }
    }
}
