using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PCDiagnostics.Server.Migrations
{
    /// <inheritdoc />
    public partial class AddDeviceDiscovery : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "DiscoveryEnabled",
                table: "Clients",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "DiscoveredDevices",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    ClientId = table.Column<int>(type: "INTEGER", nullable: false),
                    IpAddress = table.Column<string>(type: "TEXT", nullable: false),
                    MacAddress = table.Column<string>(type: "TEXT", nullable: true),
                    Hostname = table.Column<string>(type: "TEXT", nullable: true),
                    RespondedToPing = table.Column<bool>(type: "INTEGER", nullable: false),
                    FoundInArp = table.Column<bool>(type: "INTEGER", nullable: false),
                    SubnetCidr = table.Column<string>(type: "TEXT", nullable: true),
                    Status = table.Column<int>(type: "INTEGER", nullable: false),
                    FirstSeenAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                    LastSeenAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                    NetworkDeviceId = table.Column<int>(type: "INTEGER", nullable: true),
                    ResolvedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: true),
                    ResolvedByName = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DiscoveredDevices", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DiscoveredDevices_Clients_ClientId",
                        column: x => x.ClientId,
                        principalTable: "Clients",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_DiscoveredDevices_NetworkDevices_NetworkDeviceId",
                        column: x => x.NetworkDeviceId,
                        principalTable: "NetworkDevices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DiscoveredDevices_ClientId_MacAddress",
                table: "DiscoveredDevices",
                columns: new[] { "ClientId", "MacAddress" });

            migrationBuilder.CreateIndex(
                name: "IX_DiscoveredDevices_ClientId_Status",
                table: "DiscoveredDevices",
                columns: new[] { "ClientId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_DiscoveredDevices_NetworkDeviceId",
                table: "DiscoveredDevices",
                column: "NetworkDeviceId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DiscoveredDevices");

            migrationBuilder.DropColumn(
                name: "DiscoveryEnabled",
                table: "Clients");
        }
    }
}
