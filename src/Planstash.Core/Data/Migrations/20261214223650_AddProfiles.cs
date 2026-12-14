using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Planstash.Core.Data.Migrations;

/// <inheritdoc />
public partial class _20261214223650_AddProfiles : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "profiles",
            columns: table => new
            {
                id = table.Column<long>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                name = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE"),
                access = table.Column<string>(type: "TEXT", nullable: false),
                all_repositories = table.Column<bool>(type: "INTEGER", nullable: false),
                include_unassigned = table.Column<bool>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_profiles", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "profile_repos",
            columns: table => new
            {
                profile_id = table.Column<long>(type: "INTEGER", nullable: false),
                repo_path = table.Column<string>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_profile_repos", x => new { x.profile_id, x.repo_path });
                table.ForeignKey(
                    name: "FK_profile_repos_profiles_profile_id",
                    column: x => x.profile_id,
                    principalTable: "profiles",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_profiles_name",
            table: "profiles",
            column: "name",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "profile_repos");

        migrationBuilder.DropTable(
            name: "profiles");
    }
}
