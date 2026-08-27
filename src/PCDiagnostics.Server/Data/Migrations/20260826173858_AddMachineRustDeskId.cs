using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PCDiagnostics.Server.Migrations
{
    /// <inheritdoc />
    public partial class AddMachineRustDeskId : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "RustDeskId",
                table: "Machines",
                type: "TEXT",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "RustDeskId",
                table: "Machines");
        }
    }
}
