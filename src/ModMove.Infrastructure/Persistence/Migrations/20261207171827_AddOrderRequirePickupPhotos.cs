using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ModMove.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddOrderRequirePickupPhotos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "require_pickup_photos",
                table: "shipping_orders",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: true); // GB-11: orders booked before the choice keep the pickup photo review
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "require_pickup_photos",
                table: "shipping_orders");
        }
    }
}
