using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LaboratoryManagement.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RemoveCompanyUseAppSettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsActive",
                table: "AppSettings",
                type: "INTEGER",
                nullable: false,
                defaultValue: true);

            migrationBuilder.Sql("""
                UPDATE AppSettings
                SET Value = COALESCE((SELECT Name FROM Company LIMIT 1), Value)
                WHERE Key = 'Lab.Name';
                UPDATE AppSettings
                SET Value = COALESCE((SELECT Address FROM Company LIMIT 1), Value)
                WHERE Key = 'Lab.Address';
                UPDATE AppSettings
                SET Value = COALESCE((SELECT Email FROM Company LIMIT 1), Value)
                WHERE Key = 'Lab.Email';
                UPDATE AppSettings
                SET Value = COALESCE((SELECT Phone FROM Company LIMIT 1), Value)
                WHERE Key = 'Lab.Phone';
                UPDATE AppSettings
                SET Value = CASE
                        WHEN EXISTS(SELECT 1 FROM Company WHERE IsActive = 1) THEN 'true'
                        ELSE 'false'
                    END,
                    IsActive = CASE
                        WHEN EXISTS(SELECT 1 FROM Company WHERE IsActive = 1) THEN 1
                        ELSE 0
                    END
                WHERE Key = 'System.ClientActivated';
                """);

            migrationBuilder.DropTable(
                name: "Company");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Company",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Address = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false),
                    Email = table.Column<string>(type: "TEXT", maxLength: 256, nullable: false),
                    IsActive = table.Column<bool>(type: "INTEGER", nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    Phone = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Company", x => x.Id);
                });

            migrationBuilder.Sql("""
                INSERT INTO Company (Name, Address, Email, Phone, IsActive)
                SELECT
                    (SELECT Value FROM AppSettings WHERE Key = 'Lab.Name'),
                    (SELECT Value FROM AppSettings WHERE Key = 'Lab.Address'),
                    (SELECT Value FROM AppSettings WHERE Key = 'Lab.Email'),
                    (SELECT Value FROM AppSettings WHERE Key = 'Lab.Phone'),
                    (SELECT IsActive FROM AppSettings WHERE Key = 'System.ClientActivated');
                """);

            migrationBuilder.DropColumn(
                name: "IsActive",
                table: "AppSettings");
        }
    }
}
