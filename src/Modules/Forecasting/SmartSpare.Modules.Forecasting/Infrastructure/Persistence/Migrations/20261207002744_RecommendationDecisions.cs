using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Forecasting.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Recommendation decisions as events (PR 8i, #14): <c>forecasting/0026</c> records a decision (the DB twin of the decide
    /// endpoints, with the brand scope), lets the consumers link or reopen it, drops the transitional <c>decide_recommendation</c>
    /// and adds the row's version to the explanation view. SQL only; the model is unchanged.
    /// </summary>
    internal partial class RecommendationDecisions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {


            migrationBuilder.SqlResource(typeof(RecommendationDecisions).Assembly, "forecasting/0026_recommendation_decisions.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
