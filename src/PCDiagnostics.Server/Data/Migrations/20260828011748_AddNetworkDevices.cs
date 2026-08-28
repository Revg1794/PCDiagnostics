using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PCDiagnostics.Server.Migrations
{
    /// <inheritdoc />
    public partial class AddNetworkDevices : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<int>(
                name: "MachineId",
                table: "AlertEvents",
                type: "INTEGER",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "INTEGER");

            migrationBuilder.AddColumn<int>(
                name: "NetworkDeviceId",
                table: "AlertEvents",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "NetworkDevices",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    ClientId = table.Column<int>(type: "INTEGER", nullable: false),
                    Label = table.Column<string>(type: "TEXT", nullable: false),
                    Host = table.Column<string>(type: "TEXT", nullable: false),
                    DeviceType = table.Column<int>(type: "INTEGER", nullable: false),
                    TcpPort = table.Column<int>(type: "INTEGER", nullable: true),
                    AlertsEnabled = table.Column<bool>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                    IsUp = table.Column<bool>(type: "INTEGER", nullable: true),
                    ConsecutiveFailures = table.Column<int>(type: "INTEGER", nullable: false),
                    LastCheckedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: true),
                    LastSeenUpAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: true),
                    LastStateChangeAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: true),
                    DownAlertSentAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NetworkDevices", x => x.Id);
                    table.ForeignKey(
                        name: "FK_NetworkDevices_Clients_ClientId",
                        column: x => x.ClientId,
                        principalTable: "Clients",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AlertEvents_NetworkDeviceId",
                table: "AlertEvents",
                column: "NetworkDeviceId");

            migrationBuilder.CreateIndex(
                name: "IX_NetworkDevices_ClientId",
                table: "NetworkDevices",
                column: "ClientId");

            migrationBuilder.AddForeignKey(
                name: "FK_AlertEvents_NetworkDevices_NetworkDeviceId",
                table: "AlertEvents",
                column: "NetworkDeviceId",
                principalTable: "NetworkDevices",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_AlertEvents_NetworkDevices_NetworkDeviceId",
                table: "AlertEvents");

            migrationBuilder.DropTable(
                name: "NetworkDevices");

            migrationBuilder.DropIndex(
                name: "IX_AlertEvents_NetworkDeviceId",
                table: "AlertEvents");

            migrationBuilder.DropColumn(
                name: "NetworkDeviceId",
                table: "AlertEvents");

            migrationBuilder.AlterColumn<int>(
                name: "MachineId",
                table: "AlertEvents",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "INTEGER",
                oldNullable: true);
        }
    }
}
