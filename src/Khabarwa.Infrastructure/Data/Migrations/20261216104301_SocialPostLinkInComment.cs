using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Khabarwa.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class SocialPostLinkInComment : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CommentId",
                table: "SocialPosts",
                type: "character varying(128)",
                maxLength: 128,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<bool>(
                name: "LinkInComment",
                table: "SocialPosts",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CommentId",
                table: "SocialPosts");

            migrationBuilder.DropColumn(
                name: "LinkInComment",
                table: "SocialPosts");
        }
    }
}
