using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Fleet.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Repairs made of service works (PR 7m3a): the API may record a repair's works, and the database repeats the archived
    /// and scope rules (<c>fleet/0022</c>). SQL only; the model is unchanged.
    /// </summary>
    internal partial class RepairWorks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.SqlResource(typeof(RepairWorks).Assembly, "fleet/0022_repair_works.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
