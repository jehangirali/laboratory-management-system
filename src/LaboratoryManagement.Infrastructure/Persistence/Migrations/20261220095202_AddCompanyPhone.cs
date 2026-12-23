using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LaboratoryManagement.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCompanyPhone : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Phone",
                table: "Company",
                type: "TEXT",
                maxLength: 30,
                nullable: false,
                defaultValue: "");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Phone",
                table: "Company");
        }
    }
}
