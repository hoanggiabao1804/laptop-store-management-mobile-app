using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LaptopStaff.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class DiscountApprovalsAndNotifications : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "applied_approval_id",
                table: "orders",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "discount_vnd",
                table: "orders",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "subtotal_vnd",
                table: "orders",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            // Existing orders had no discount: subtotal equals total.
            migrationBuilder.Sql("UPDATE orders SET subtotal_vnd = total_vnd, discount_vnd = 0;");

            migrationBuilder.CreateTable(
                name: "discount_approval_requests",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    store_id = table.Column<Guid>(type: "uuid", nullable: false),
                    requested_by_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_version = table.Column<int>(type: "integer", nullable: false),
                    subtotal_vnd = table.Column<long>(type: "bigint", nullable: false),
                    discount_vnd = table.Column<long>(type: "bigint", nullable: false),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    reviewed_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    reviewed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    review_note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    closed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    close_reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_discount_approval_requests", x => x.id);
                    table.CheckConstraint("ck_approval_discount_range", "discount_vnd > 0 AND discount_vnd < subtotal_vnd");
                    table.ForeignKey(
                        name: "fk_discount_approval_requests_order_id",
                        column: x => x.order_id,
                        principalTable: "orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_discount_approval_requests_requested_by_id",
                        column: x => x.requested_by_id,
                        principalTable: "staff_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_discount_approval_requests_reviewed_by_id",
                        column: x => x.reviewed_by_id,
                        principalTable: "staff_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_discount_approval_requests_store_id",
                        column: x => x.store_id,
                        principalTable: "stores",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "notifications",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    body = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: true),
                    approval_request_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    read_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_notifications", x => x.id);
                    table.ForeignKey(
                        name: "fk_notifications_approval_request_id",
                        column: x => x.approval_request_id,
                        principalTable: "discount_approval_requests",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_notifications_order_id",
                        column: x => x.order_id,
                        principalTable: "orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_notifications_user_id",
                        column: x => x.user_id,
                        principalTable: "staff_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_orders_applied_approval_id",
                table: "orders",
                column: "applied_approval_id");

            migrationBuilder.AddCheckConstraint(
                name: "ck_orders_discount",
                table: "orders",
                sql: "discount_vnd >= 0 AND discount_vnd <= subtotal_vnd AND total_vnd = subtotal_vnd - discount_vnd");

            migrationBuilder.CreateIndex(
                name: "ix_discount_approval_requests_order_id",
                table: "discount_approval_requests",
                column: "order_id");

            migrationBuilder.CreateIndex(
                name: "ix_discount_approval_requests_requested_by_id",
                table: "discount_approval_requests",
                column: "requested_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_discount_approval_requests_reviewed_by_id",
                table: "discount_approval_requests",
                column: "reviewed_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_discount_approval_requests_store_id_status",
                table: "discount_approval_requests",
                columns: new[] { "store_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ux_approval_one_open_per_order",
                table: "discount_approval_requests",
                column: "order_id",
                unique: true,
                filter: "status IN ('PENDING', 'APPROVED')");

            migrationBuilder.CreateIndex(
                name: "ix_notifications_approval_request_id",
                table: "notifications",
                column: "approval_request_id");

            migrationBuilder.CreateIndex(
                name: "ix_notifications_order_id",
                table: "notifications",
                column: "order_id");

            migrationBuilder.CreateIndex(
                name: "ix_notifications_user_id_created_at",
                table: "notifications",
                columns: new[] { "user_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_notifications_user_id_read_at",
                table: "notifications",
                columns: new[] { "user_id", "read_at" });

            migrationBuilder.AddForeignKey(
                name: "fk_orders_applied_approval_id",
                table: "orders",
                column: "applied_approval_id",
                principalTable: "discount_approval_requests",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_orders_applied_approval_id",
                table: "orders");

            migrationBuilder.DropTable(
                name: "notifications");

            migrationBuilder.DropTable(
                name: "discount_approval_requests");

            migrationBuilder.DropIndex(
                name: "ix_orders_applied_approval_id",
                table: "orders");

            migrationBuilder.DropCheckConstraint(
                name: "ck_orders_discount",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "applied_approval_id",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "discount_vnd",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "subtotal_vnd",
                table: "orders");
        }
    }
}
