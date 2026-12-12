using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ModMove.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DropOrderRequirePickupPhotos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // DECISIONS 6.3: the customer no longer reviews pickup photos. An order still waiting for that review
            // (PickedUp) goes on to InTransit, its photos count as verified, and the move is written to the history.
            migrationBuilder.Sql(@"
                INSERT INTO order_status_histories (order_id, from_status, to_status, changed_by_role, changed_by_user_id, note, created_at)
                SELECT id, 'PickedUp', 'InTransit', 'System', NULL, 'Pickup photo review removed', UTC_TIMESTAMP(6)
                FROM shipping_orders WHERE order_status = 'PickedUp';");
            migrationBuilder.Sql(@"
                UPDATE proof_of_deliveries SET proof_status = 'Verified', rejection_reason = NULL
                WHERE order_id IN (SELECT id FROM shipping_orders WHERE order_status = 'PickedUp');");
            migrationBuilder.Sql("UPDATE shipping_orders SET order_status = 'InTransit', row_version = row_version + 1 WHERE order_status = 'PickedUp';");

            migrationBuilder.DropColumn(
                name: "require_pickup_photos",
                table: "shipping_orders");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "require_pickup_photos",
                table: "shipping_orders",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: false);
        }
    }
}
