using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Khabarwa.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class McpKeyPermissionsColumn : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Permissions",
                table: "McpAccessKeys",
                type: "integer",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Permissions",
                table: "McpAccessKeys");
        }
    }
}
