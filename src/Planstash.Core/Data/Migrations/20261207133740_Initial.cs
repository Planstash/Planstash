using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Planstash.Core.Data.Migrations;

/// <inheritdoc />
public partial class _20261207133740_Initial : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "meta",
            columns: table => new
            {
                key = table.Column<string>(type: "TEXT", nullable: false),
                value = table.Column<long>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_meta", x => x.key);
            });

        migrationBuilder.CreateTable(
            name: "plan_groups",
            columns: table => new
            {
                id = table.Column<long>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                name = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE")
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_plan_groups", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "repo_rules",
            columns: table => new
            {
                repo_path = table.Column<string>(type: "TEXT", nullable: false),
                kind = table.Column<string>(type: "TEXT", nullable: false),
                pattern = table.Column<string>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_repo_rules", x => new { x.repo_path, x.kind, x.pattern });
            });

        migrationBuilder.CreateTable(
            name: "roots",
            columns: table => new
            {
                id = table.Column<long>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                path = table.Column<string>(type: "TEXT", nullable: false),
                last_attempt_at = table.Column<string>(type: "TEXT", nullable: true),
                last_success_at = table.Column<string>(type: "TEXT", nullable: true),
                last_error = table.Column<string>(type: "TEXT", nullable: true),
                removed_at = table.Column<string>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_roots", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "scan_lease",
            columns: table => new
            {
                root_id = table.Column<long>(type: "INTEGER", nullable: false),
                owner = table.Column<string>(type: "TEXT", nullable: false),
                expires_at = table.Column<long>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_scan_lease", x => x.root_id);
            });

        migrationBuilder.CreateTable(
            name: "repos",
            columns: table => new
            {
                id = table.Column<long>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                root_id = table.Column<long>(type: "INTEGER", nullable: false),
                path = table.Column<string>(type: "TEXT", nullable: false),
                rel_path = table.Column<string>(type: "TEXT", nullable: false),
                name = table.Column<string>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_repos", x => x.id);
                table.ForeignKey(
                    name: "FK_repos_roots_root_id",
                    column: x => x.root_id,
                    principalTable: "roots",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "plans",
            columns: table => new
            {
                id = table.Column<long>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                repo_id = table.Column<long>(type: "INTEGER", nullable: true),
                source = table.Column<string>(type: "TEXT", nullable: false),
                title = table.Column<string>(type: "TEXT", nullable: false),
                rel_path = table.Column<string>(type: "TEXT", nullable: true),
                markdown = table.Column<string>(type: "TEXT", nullable: true),
                content_hash = table.Column<string>(type: "TEXT", nullable: true),
                size = table.Column<long>(type: "INTEGER", nullable: true),
                mtime = table.Column<long>(type: "INTEGER", nullable: true),
                file_status = table.Column<string>(type: "TEXT", nullable: true),
                local_status = table.Column<string>(type: "TEXT", nullable: true),
                local_snapshot = table.Column<string>(type: "TEXT", nullable: true),
                availability = table.Column<string>(type: "TEXT", nullable: false, defaultValue: "ok"),
                revision = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L),
                updated_at = table.Column<string>(type: "TEXT", nullable: false),
                request_id = table.Column<string>(type: "TEXT", nullable: true),
                request_hash = table.Column<string>(type: "TEXT", nullable: true),
                tasks_done = table.Column<int>(type: "INTEGER", nullable: false, defaultValue: 0),
                tasks_total = table.Column<int>(type: "INTEGER", nullable: false, defaultValue: 0),
                priority = table.Column<string>(type: "TEXT", nullable: false, defaultValue: "normal"),
                group_id = table.Column<long>(type: "INTEGER", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_plans", x => x.id);
                table.ForeignKey(
                    name: "FK_plans_plan_groups_group_id",
                    column: x => x.group_id,
                    principalTable: "plan_groups",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_plans_repos_repo_id",
                    column: x => x.repo_id,
                    principalTable: "repos",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "accesses",
            columns: table => new
            {
                id = table.Column<long>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                plan_id = table.Column<long>(type: "INTEGER", nullable: false),
                at = table.Column<string>(type: "TEXT", nullable: false),
                actor = table.Column<string>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_accesses", x => x.id);
                table.ForeignKey(
                    name: "FK_accesses_plans_plan_id",
                    column: x => x.plan_id,
                    principalTable: "plans",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "claim_log",
            columns: table => new
            {
                id = table.Column<long>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                plan_id = table.Column<long>(type: "INTEGER", nullable: false),
                at = table.Column<string>(type: "TEXT", nullable: false),
                actor = table.Column<string>(type: "TEXT", nullable: false),
                session_label = table.Column<string>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_claim_log", x => x.id);
                table.ForeignKey(
                    name: "FK_claim_log_plans_plan_id",
                    column: x => x.plan_id,
                    principalTable: "plans",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "events",
            columns: table => new
            {
                id = table.Column<long>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                plan_id = table.Column<long>(type: "INTEGER", nullable: false),
                at = table.Column<string>(type: "TEXT", nullable: false),
                from_status = table.Column<string>(type: "TEXT", nullable: true),
                to_status = table.Column<string>(type: "TEXT", nullable: false),
                actor = table.Column<string>(type: "TEXT", nullable: false),
                note = table.Column<string>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_events", x => x.id);
                table.ForeignKey(
                    name: "FK_events_plans_plan_id",
                    column: x => x.plan_id,
                    principalTable: "plans",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "plan_claims",
            columns: table => new
            {
                plan_id = table.Column<long>(type: "INTEGER", nullable: false),
                token = table.Column<string>(type: "TEXT", nullable: false),
                actor = table.Column<string>(type: "TEXT", nullable: false),
                session_label = table.Column<string>(type: "TEXT", nullable: false),
                branch = table.Column<string>(type: "TEXT", nullable: true),
                worktree = table.Column<string>(type: "TEXT", nullable: true),
                head_commit = table.Column<string>(type: "TEXT", nullable: true),
                claimed_at = table.Column<string>(type: "TEXT", nullable: false),
                expires_at = table.Column<string>(type: "TEXT", nullable: false),
                ttl_minutes = table.Column<int>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_plan_claims", x => x.plan_id);
                table.ForeignKey(
                    name: "FK_plan_claims_plans_plan_id",
                    column: x => x.plan_id,
                    principalTable: "plans",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "plan_links",
            columns: table => new
            {
                plan_id = table.Column<long>(type: "INTEGER", nullable: false),
                depends_on_id = table.Column<long>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_plan_links", x => new { x.plan_id, x.depends_on_id });
                table.ForeignKey(
                    name: "FK_plan_links_plans_depends_on_id",
                    column: x => x.depends_on_id,
                    principalTable: "plans",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_plan_links_plans_plan_id",
                    column: x => x.plan_id,
                    principalTable: "plans",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "plan_notes",
            columns: table => new
            {
                id = table.Column<long>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                plan_id = table.Column<long>(type: "INTEGER", nullable: false),
                at = table.Column<string>(type: "TEXT", nullable: false),
                actor = table.Column<string>(type: "TEXT", nullable: false),
                session_label = table.Column<string>(type: "TEXT", nullable: true),
                kind = table.Column<string>(type: "TEXT", nullable: false),
                body = table.Column<string>(type: "TEXT", nullable: false),
                branch = table.Column<string>(type: "TEXT", nullable: true),
                head_commit = table.Column<string>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_plan_notes", x => x.id);
                table.ForeignKey(
                    name: "FK_plan_notes_plans_plan_id",
                    column: x => x.plan_id,
                    principalTable: "plans",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.InsertData(
            table: "meta",
            columns: new[] { "key", "value" },
            values: new object[] { "change_seq", 0L });

        migrationBuilder.CreateIndex(
            name: "accesses_plan",
            table: "accesses",
            columns: new[] { "plan_id", "id" });

        migrationBuilder.CreateIndex(
            name: "IX_claim_log_plan_id",
            table: "claim_log",
            column: "plan_id");

        migrationBuilder.CreateIndex(
            name: "IX_events_plan_id",
            table: "events",
            column: "plan_id");

        migrationBuilder.CreateIndex(
            name: "IX_plan_groups_name",
            table: "plan_groups",
            column: "name",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_plan_links_depends_on_id",
            table: "plan_links",
            column: "depends_on_id");

        migrationBuilder.CreateIndex(
            name: "plan_notes_plan",
            table: "plan_notes",
            columns: new[] { "plan_id", "id" });

        migrationBuilder.CreateIndex(
            name: "IX_plans_group_id",
            table: "plans",
            column: "group_id");

        migrationBuilder.CreateIndex(
            name: "IX_plans_request_id",
            table: "plans",
            column: "request_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "plans_file",
            table: "plans",
            columns: new[] { "repo_id", "rel_path" },
            unique: true,
            filter: "source = 'file'");

        migrationBuilder.CreateIndex(
            name: "IX_repos_path",
            table: "repos",
            column: "path",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_repos_root_id",
            table: "repos",
            column: "root_id");

        migrationBuilder.CreateIndex(
            name: "IX_roots_path",
            table: "roots",
            column: "path",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "accesses");

        migrationBuilder.DropTable(
            name: "claim_log");

        migrationBuilder.DropTable(
            name: "events");

        migrationBuilder.DropTable(
            name: "meta");

        migrationBuilder.DropTable(
            name: "plan_claims");

        migrationBuilder.DropTable(
            name: "plan_links");

        migrationBuilder.DropTable(
            name: "plan_notes");

        migrationBuilder.DropTable(
            name: "repo_rules");

        migrationBuilder.DropTable(
            name: "scan_lease");

        migrationBuilder.DropTable(
            name: "plans");

        migrationBuilder.DropTable(
            name: "plan_groups");

        migrationBuilder.DropTable(
            name: "repos");

        migrationBuilder.DropTable(
            name: "roots");
    }
}
