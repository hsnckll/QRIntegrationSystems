using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace QrIntegrationSystems.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddPackagesAndBusinessPackages : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Packages",
                schema: "public",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Description = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: true),
                    Features = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Packages", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "BusinessPackages",
                schema: "public",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    BusinessId = table.Column<int>(type: "integer", nullable: false),
                    PackageId = table.Column<int>(type: "integer", nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    AssignedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ExpiresAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BusinessPackages", x => x.Id);
                    table.ForeignKey(
                        name: "FK_BusinessPackages_Businesses_BusinessId",
                        column: x => x.BusinessId,
                        principalSchema: "public",
                        principalTable: "Businesses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BusinessPackages_Packages_PackageId",
                        column: x => x.PackageId,
                        principalSchema: "public",
                        principalTable: "Packages",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                schema: "public",
                table: "Packages",
                columns: new[] { "Id", "Code", "CreatedAt", "Description", "Features", "IsActive", "Name", "UpdatedAt" },
                values: new object[] { 1, "ai-chatbot", new DateTime(2026, 12, 8, 0, 0, 0, 0, DateTimeKind.Utc), "Müşteri sorularına işletmenin güncel menü veritabanından fiyat ve içerik bazlı öneri sunan yapay zeka asistanı.", "chatbot", true, "Yapay Zeka Menü Asistanı", null });

            migrationBuilder.CreateIndex(
                name: "IX_BusinessPackages_BusinessId_PackageId",
                schema: "public",
                table: "BusinessPackages",
                columns: new[] { "BusinessId", "PackageId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_BusinessPackages_PackageId",
                schema: "public",
                table: "BusinessPackages",
                column: "PackageId");

            migrationBuilder.CreateIndex(
                name: "IX_Packages_Code",
                schema: "public",
                table: "Packages",
                column: "Code",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "BusinessPackages",
                schema: "public");

            migrationBuilder.DropTable(
                name: "Packages",
                schema: "public");
        }
    }
}
