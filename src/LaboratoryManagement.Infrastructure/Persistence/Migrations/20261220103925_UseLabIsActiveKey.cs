using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LaboratoryManagement.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class UseLabIsActiveKey : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                INSERT INTO AppSettings (Key, Value, Description, [Group])
                SELECT
                    'Lab.IsActive',
                    CASE WHEN IsActive THEN 'true' ELSE 'false' END,
                    'Whether this laboratory installation has been activated',
                    'Laboratory'
                FROM AppSettings
                WHERE Key = 'System.ClientActivated';

                DELETE FROM AppSettings
                WHERE Key = 'System.ClientActivated';
                """);

            migrationBuilder.DropColumn(
                name: "IsActive",
                table: "AppSettings");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsActive",
                table: "AppSettings",
                type: "INTEGER",
                nullable: false,
                defaultValue: true);

            migrationBuilder.Sql("""
                INSERT INTO AppSettings (Key, Value, Description, [Group], IsActive)
                SELECT
                    'System.ClientActivated',
                    Value,
                    'Whether this client has been activated',
                    'System',
                    CASE WHEN Value = 'true' THEN 1 ELSE 0 END
                FROM AppSettings
                WHERE Key = 'Lab.IsActive';

                DELETE FROM AppSettings
                WHERE Key = 'Lab.IsActive';
                """);
        }
    }
}
