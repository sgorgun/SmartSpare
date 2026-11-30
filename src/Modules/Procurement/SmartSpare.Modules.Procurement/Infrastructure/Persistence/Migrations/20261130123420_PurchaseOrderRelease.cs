using System;
using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Procurement.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Purchase orders are released, not self-approved (STAGE_7_PLAN 5.1 and 14.12, PR 7o1b): the decision stored at submit,
    /// the release columns and their CHECKs. <c>procurement/0015</c> runs between the new columns and the new CHECKs: it
    /// backfills the orders of the former rule and redefines submit, approve and the line and header guards.
    /// </summary>
    internal partial class PurchaseOrderRelease : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_purchase_order_approved",
                schema: "procurement",
                table: "purchase_order");

            migrationBuilder.DropCheckConstraint(
                name: "ck_purchase_order_four_eyes",
                schema: "procurement",
                table: "purchase_order");

            migrationBuilder.AlterColumn<Guid>(
                name: "approved_by",
                schema: "procurement",
                table: "purchase_order",
                type: "uuid",
                nullable: true,
                comment: "The approver (iam.app_user), only for an order that required approval; never its author. NULL for an automatic release.",
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true,
                oldComment: "User who performed the step (iam.app_user).");

            migrationBuilder.AddColumn<bool>(
                name: "approval_required",
                schema: "procurement",
                table: "purchase_order",
                type: "boolean",
                nullable: true,
                comment: "Decided and stored at submit (STAGE_7_PLAN 14.12): TRUE above the currency's threshold or without one; NULL before submit.")
                .Annotation("Relational:ColumnOrder", 18);

            migrationBuilder.AddColumn<string>(
                name: "release_kind",
                schema: "procurement",
                table: "purchase_order",
                type: "character varying(25)",
                nullable: true,
                comment: "AUTO_BELOW_THRESHOLD (released at submit, no approval) or APPROVED (approved by someone other than the author).")
                .Annotation("Relational:ColumnOrder", 21);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "released_at",
                schema: "procurement",
                table: "purchase_order",
                type: "timestamp with time zone",
                nullable: true,
                comment: "Time of the release.")
                .Annotation("Relational:ColumnOrder", 20);

            migrationBuilder.AddColumn<Guid>(
                name: "released_by",
                schema: "procurement",
                table: "purchase_order",
                type: "uuid",
                nullable: true,
                comment: "Who released the order: the submitter of an automatic release, the approver otherwise (iam.app_user).")
                .Annotation("Relational:ColumnOrder", 19);

            migrationBuilder.SqlResource(typeof(PurchaseOrderRelease).Assembly, "procurement/0015_purchase_order_release.sql");

            migrationBuilder.AddCheckConstraint(
                name: "ck_purchase_order_approved",
                schema: "procurement",
                table: "purchase_order",
                sql: "((status = ANY (ARRAY['draft'::procurement.po_status, 'pending_approval'::procurement.po_status, 'cancelled'::procurement.po_status])) OR ((released_by IS NOT NULL) AND (released_at IS NOT NULL) AND (release_kind IS NOT NULL)))");

            migrationBuilder.AddCheckConstraint(
                name: "ck_purchase_order_four_eyes",
                schema: "procurement",
                table: "purchase_order",
                sql: "((approved_by IS NULL) OR (approved_by <> created_by))");

            migrationBuilder.AddCheckConstraint(
                name: "ck_purchase_order_release_approved",
                schema: "procurement",
                table: "purchase_order",
                sql: "(((release_kind)::text IS DISTINCT FROM 'APPROVED'::text) OR ((approved_by IS NOT NULL) AND (approved_at IS NOT NULL) AND approval_required))");

            migrationBuilder.AddCheckConstraint(
                name: "ck_purchase_order_release_auto",
                schema: "procurement",
                table: "purchase_order",
                sql: "(((release_kind)::text IS DISTINCT FROM 'AUTO_BELOW_THRESHOLD'::text) OR ((approved_by IS NULL) AND (NOT approval_required)))");

            migrationBuilder.AddCheckConstraint(
                name: "ck_purchase_order_release_kind",
                schema: "procurement",
                table: "purchase_order",
                sql: "((release_kind IS NULL) OR ((release_kind)::text = ANY (ARRAY['AUTO_BELOW_THRESHOLD'::text, 'APPROVED'::text])))");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_purchase_order_approved",
                schema: "procurement",
                table: "purchase_order");

            migrationBuilder.DropCheckConstraint(
                name: "ck_purchase_order_four_eyes",
                schema: "procurement",
                table: "purchase_order");

            migrationBuilder.DropCheckConstraint(
                name: "ck_purchase_order_release_approved",
                schema: "procurement",
                table: "purchase_order");

            migrationBuilder.DropCheckConstraint(
                name: "ck_purchase_order_release_auto",
                schema: "procurement",
                table: "purchase_order");

            migrationBuilder.DropCheckConstraint(
                name: "ck_purchase_order_release_kind",
                schema: "procurement",
                table: "purchase_order");

            migrationBuilder.DropColumn(
                name: "approval_required",
                schema: "procurement",
                table: "purchase_order");

            migrationBuilder.DropColumn(
                name: "release_kind",
                schema: "procurement",
                table: "purchase_order");

            migrationBuilder.DropColumn(
                name: "released_at",
                schema: "procurement",
                table: "purchase_order");

            migrationBuilder.DropColumn(
                name: "released_by",
                schema: "procurement",
                table: "purchase_order");

            migrationBuilder.AlterColumn<Guid>(
                name: "approved_by",
                schema: "procurement",
                table: "purchase_order",
                type: "uuid",
                nullable: true,
                comment: "User who performed the step (iam.app_user).",
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true,
                oldComment: "The approver (iam.app_user), only for an order that required approval; never its author. NULL for an automatic release.");

            migrationBuilder.AddCheckConstraint(
                name: "ck_purchase_order_approved",
                schema: "procurement",
                table: "purchase_order",
                sql: "((status = ANY (ARRAY['draft'::procurement.po_status, 'pending_approval'::procurement.po_status, 'cancelled'::procurement.po_status])) OR ((approved_by IS NOT NULL) AND (approved_at IS NOT NULL)))");

            migrationBuilder.AddCheckConstraint(
                name: "ck_purchase_order_four_eyes",
                schema: "procurement",
                table: "purchase_order",
                sql: "((approved_by IS NULL) OR (total_amount <= (5000)::numeric) OR (approved_by <> created_by))");
        }
    }
}
