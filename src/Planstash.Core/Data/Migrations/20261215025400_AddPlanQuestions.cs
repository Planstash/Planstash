using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Planstash.Core.Data.Migrations;

/// <inheritdoc />
public partial class _20261215025400_AddPlanQuestions : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "plan_questions",
            columns: table => new
            {
                id = table.Column<long>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                plan_id = table.Column<long>(type: "INTEGER", nullable: false),
                at = table.Column<string>(type: "TEXT", nullable: false),
                actor = table.Column<string>(type: "TEXT", nullable: false),
                text = table.Column<string>(type: "TEXT", nullable: false),
                answered_at = table.Column<string>(type: "TEXT", nullable: true),
                answered_by = table.Column<string>(type: "TEXT", nullable: true),
                answer = table.Column<string>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_plan_questions", x => x.id);
                table.ForeignKey(
                    name: "FK_plan_questions_plans_plan_id",
                    column: x => x.plan_id,
                    principalTable: "plans",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "plan_questions_plan",
            table: "plan_questions",
            columns: new[] { "plan_id", "id" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "plan_questions");
    }
}
