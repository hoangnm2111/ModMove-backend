using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ModMove.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddDriverInfoRequestToRefunds : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "driver_evidence_urls",
                table: "refunds",
                type: "json",
                nullable: true,
                collation: "utf8mb4_unicode_ci");

            migrationBuilder.AddColumn<string>(
                name: "driver_info_request_note",
                table: "refunds",
                type: "varchar(1000)",
                maxLength: 1000,
                nullable: true,
                collation: "utf8mb4_unicode_ci");

            migrationBuilder.AddColumn<long>(
                name: "driver_info_target_id",
                table: "refunds",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "driver_reply",
                table: "refunds",
                type: "varchar(1000)",
                maxLength: 1000,
                nullable: true,
                collation: "utf8mb4_unicode_ci");

            migrationBuilder.CreateIndex(
                name: "IX_refunds_driver_info_target_id",
                table: "refunds",
                column: "driver_info_target_id");

            migrationBuilder.AddForeignKey(
                name: "FK_refunds_users_driver_info_target_id",
                table: "refunds",
                column: "driver_info_target_id",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_refunds_users_driver_info_target_id",
                table: "refunds");

            migrationBuilder.DropIndex(
                name: "IX_refunds_driver_info_target_id",
                table: "refunds");

            migrationBuilder.DropColumn(
                name: "driver_evidence_urls",
                table: "refunds");

            migrationBuilder.DropColumn(
                name: "driver_info_request_note",
                table: "refunds");

            migrationBuilder.DropColumn(
                name: "driver_info_target_id",
                table: "refunds");

            migrationBuilder.DropColumn(
                name: "driver_reply",
                table: "refunds");
        }
    }
}
