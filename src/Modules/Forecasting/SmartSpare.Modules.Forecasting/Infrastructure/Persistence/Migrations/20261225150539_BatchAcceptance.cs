using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Forecasting.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Purchases accepted in batches (#657): <c>recommendation.decided_in_batch</c>, false for every existing decision, and
    /// <c>forecasting/0027</c>, which gives <c>record_recommendation_decision</c> a fifth parameter with a default, so a call
    /// with four arguments (the service version deployed before this migration) still works.
    /// </summary>
    internal partial class BatchAcceptance : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "decided_in_batch",
                schema: "forecast",
                table: "recommendation",
                type: "boolean",
                nullable: false,
                defaultValue: false,
                comment: "Accepted together with others in a batch (#657); false for an individual decision. KPI-04 counts both and shows the individual ones apart.")
                .Annotation("Relational:ColumnOrder", 31);

            migrationBuilder.AddCheckConstraint(
                name: "ck_recommendation_batch",
                schema: "forecast",
                table: "recommendation",
                sql: "((NOT decided_in_batch) OR ((status = 'accepted'::forecast.recommendation_status) AND (kind = 'purchase'::forecast.recommendation_kind)))");

            migrationBuilder.SqlResource(typeof(BatchAcceptance).Assembly, "forecasting/0027_batch_acceptance.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
