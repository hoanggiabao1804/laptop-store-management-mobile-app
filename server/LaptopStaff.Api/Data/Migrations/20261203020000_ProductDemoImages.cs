using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LaptopStaff.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class ProductDemoImages : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "image_alt",
                table: "products",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "image_source_url",
                table: "products",
                type: "character varying(2048)",
                maxLength: 2048,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "image_url",
                table: "products",
                type: "character varying(2048)",
                maxLength: 2048,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "image_alt",
                table: "products");

            migrationBuilder.DropColumn(
                name: "image_source_url",
                table: "products");

            migrationBuilder.DropColumn(
                name: "image_url",
                table: "products");
        }
    }
}
