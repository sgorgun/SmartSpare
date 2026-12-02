using System;
using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace SmartSpare.Modules.Forecasting.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// The hyperparameter search (PR 8f2b1, STAGE_8_PLAN 15.1): its runs, trials and learning curve, with their grants
    /// (<c>forecasting/0013</c>).
    /// </summary>
    internal partial class HyperparameterSearch : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "hyperparameter_search",
                schema: "forecast",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false, comment: "Search id.")
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    seed = table.Column<int>(type: "integer", nullable: false, comment: "Seed of the trial draw and of every training."),
                    trial_count = table.Column<int>(type: "integer", nullable: false, comment: "Trials run; trial 0 is ADR 0034's set."),
                    chosen_trial = table.Column<int>(type: "integer", nullable: true, comment: "Trial with the lowest validation RMSSE (ties to fewer trees); NULL while running."),
                    series_count = table.Column<int>(type: "integer", nullable: false, comment: "Series the trials were scored on."),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, comment: "When the search started."),
                    finished_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true, comment: "When it finished; NULL while running.")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_hyperparameter_search", x => x.id);
                    table.CheckConstraint("ck_hyperparameter_search_trials", "trial_count >= 1");
                },
                comment: "A run of the seeded random search over the FastTree hyperparameters, scored on the validation origins (STAGE_8_PLAN 15.1).");

            migrationBuilder.CreateTable(
                name: "hyperparameter_trial",
                schema: "forecast",
                columns: table => new
                {
                    search_id = table.Column<int>(type: "integer", nullable: false, comment: "Search."),
                    trial = table.Column<int>(type: "integer", nullable: false, comment: "Trial number; 0 is ADR 0034's set."),
                    trees = table.Column<int>(type: "integer", nullable: false, comment: "Number of trees."),
                    leaves = table.Column<int>(type: "integer", nullable: false, comment: "Leaves per tree."),
                    min_examples_per_leaf = table.Column<int>(type: "integer", nullable: false, comment: "Minimum examples per leaf."),
                    learning_rate = table.Column<decimal>(type: "numeric(8,4)", nullable: false, comment: "Learning rate."),
                    tweedie_power = table.Column<decimal>(type: "numeric(4,2)", nullable: false, comment: "Tweedie variance power."),
                    validation_rmsse = table.Column<decimal>(type: "numeric(10,4)", nullable: false, comment: "Series-weighted mean RMSSE on the validation origins."),
                    validation_mase = table.Column<decimal>(type: "numeric(10,4)", nullable: false, comment: "Series-weighted mean MASE on the validation origins."),
                    seconds = table.Column<decimal>(type: "numeric(10,1)", nullable: false, comment: "Time the trial took.")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_hyperparameter_trial", x => new { x.search_id, x.trial });
                    table.ForeignKey(
                        name: "fk_hyperparameter_trial_search",
                        column: x => x.search_id,
                        principalSchema: "forecast",
                        principalTable: "hyperparameter_search",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                },
                comment: "One trial of a hyperparameter search with its scores on the validation origins 1-6 (STAGE_8_PLAN 15.1, 15.15).");

            migrationBuilder.CreateTable(
                name: "learning_curve",
                schema: "forecast",
                columns: table => new
                {
                    search_id = table.Column<int>(type: "integer", nullable: false, comment: "Search."),
                    trees = table.Column<int>(type: "integer", nullable: false, comment: "Number of trees."),
                    validation_rmsse = table.Column<decimal>(type: "numeric(10,4)", nullable: false, comment: "Series-weighted mean RMSSE on the validation origins."),
                    training_rmse = table.Column<decimal>(type: "numeric(12,4)", nullable: false, comment: "RMSE on the training rows of the last validation origin, in units."),
                    validation_rmse = table.Column<decimal>(type: "numeric(12,4)", nullable: false, comment: "RMSE on the forecast rows of the last validation origin, in units.")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_learning_curve", x => new { x.search_id, x.trees });
                    table.ForeignKey(
                        name: "fk_learning_curve_search",
                        column: x => x.search_id,
                        principalSchema: "forecast",
                        principalTable: "hyperparameter_search",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                },
                comment: "Learning curve of a search's chosen set per tree count: validation RMSSE and RMSE, and RMSE on the training rows (STAGE_8_PLAN 15.1).");
        
            migrationBuilder.SqlResource(typeof(HyperparameterSearch).Assembly, "forecasting/0013_hyperparameter_search.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "hyperparameter_trial",
                schema: "forecast");

            migrationBuilder.DropTable(
                name: "learning_curve",
                schema: "forecast");

            migrationBuilder.DropTable(
                name: "hyperparameter_search",
                schema: "forecast");
        }
    }
}
