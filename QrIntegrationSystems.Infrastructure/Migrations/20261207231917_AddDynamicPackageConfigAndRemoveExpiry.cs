using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace QrIntegrationSystems.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddDynamicPackageConfigAndRemoveExpiry : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ExpiresAt",
                schema: "public",
                table: "BusinessPackages");

            migrationBuilder.AddColumn<string>(
                name: "ConfigSchemaJson",
                schema: "public",
                table: "Packages",
                type: "character varying(4000)",
                maxLength: 4000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ConfigJson",
                schema: "public",
                table: "BusinessPackages",
                type: "character varying(8000)",
                maxLength: 8000,
                nullable: true);

            migrationBuilder.UpdateData(
                schema: "public",
                table: "Packages",
                keyColumn: "Id",
                keyValue: 1,
                column: "ConfigSchemaJson",
                value: "[{\"key\":\"groqApiKey\",\"label\":\"Groq API Anahtarı\",\"type\":\"secret\",\"required\":true,\"placeholder\":\"gsk_...\",\"helpText\":\"Bu işletmenin chatbot istekleri için kullanılacak Groq API anahtarı (veritabanında şifreli saklanır).\"},{\"key\":\"groqModel\",\"label\":\"Yapay Zeka Modeli\",\"type\":\"select\",\"required\":false,\"defaultValue\":\"openai/gpt-oss-20b\",\"helpText\":\"GPT-OSS 20B üretim için en ekonomik ve hızlı seçenektir.\",\"options\":[{\"value\":\"openai/gpt-oss-20b\",\"label\":\"GPT-OSS 20B (Önerilen · En Ekonomik)\"},{\"value\":\"openai/gpt-oss-120b\",\"label\":\"GPT-OSS 120B (Yüksek Kalite · Dengeli)\"},{\"value\":\"qwen/qwen3.8-27b\",\"label\":\"Qwen 3.8 27B (Preview · Yüksek Maliyet)\"}]}]");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ConfigSchemaJson",
                schema: "public",
                table: "Packages");

            migrationBuilder.DropColumn(
                name: "ConfigJson",
                schema: "public",
                table: "BusinessPackages");

            migrationBuilder.AddColumn<DateTime>(
                name: "ExpiresAt",
                schema: "public",
                table: "BusinessPackages",
                type: "timestamp with time zone",
                nullable: true);
        }
    }
}
