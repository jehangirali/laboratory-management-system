using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LaboratoryManagement.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RenameCompanyTableToCompany : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropPrimaryKey(
                name: "PK_CompanyTable",
                table: "CompanyTable");

            migrationBuilder.RenameTable(
                name: "CompanyTable",
                newName: "Company");

            migrationBuilder.AddPrimaryKey(
                name: "PK_Company",
                table: "Company",
                column: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropPrimaryKey(
                name: "PK_Company",
                table: "Company");

            migrationBuilder.RenameTable(
                name: "Company",
                newName: "CompanyTable");

            migrationBuilder.AddPrimaryKey(
                name: "PK_CompanyTable",
                table: "CompanyTable",
                column: "Id");
        }
    }
}
