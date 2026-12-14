using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Planstash.Core.Data.Migrations;

/// <inheritdoc />
public partial class _20261215025534_AddVerifyRuns : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "verify_command",
            table: "plans",
            type: "TEXT",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "verify_runs",
            columns: table => new
            {
                id = table.Column<long>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                plan_id = table.Column<long>(type: "INTEGER", nullable: false),
                at = table.Column<string>(type: "TEXT", nullable: false),
                command = table.Column<string>(type: "TEXT", nullable: false),
                passed = table.Column<bool>(type: "INTEGER", nullable: false),
                exit_code = table.Column<int>(type: "INTEGER", nullable: true),
                duration_ms = table.Column<long>(type: "INTEGER", nullable: false),
                output_tail = table.Column<string>(type: "TEXT", nullable: false),
                actor = table.Column<string>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_verify_runs", x => x.id);
                table.ForeignKey(
                    name: "FK_verify_runs_plans_plan_id",
                    column: x => x.plan_id,
                    principalTable: "plans",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "verify_runs_plan",
            table: "verify_runs",
            columns: new[] { "plan_id", "id" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "verify_runs");

        migrationBuilder.DropColumn(
            name: "verify_command",
            table: "plans");
    }
}
