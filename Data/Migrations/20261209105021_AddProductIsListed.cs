using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace online_shopping.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddProductIsListed : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsListed",
                table: "Products",
                type: "boolean",
                nullable: false,
                defaultValue: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "IsListed",
                table: "Products");
        }
    }
}
