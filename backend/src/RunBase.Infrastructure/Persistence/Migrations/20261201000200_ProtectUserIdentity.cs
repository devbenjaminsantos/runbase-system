using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace RunBase.Infrastructure.Persistence.Migrations;

[DbContext(typeof(RunBaseDbContext))]
[Migration("20261201000200_ProtectUserIdentity")]
public sealed class ProtectUserIdentity : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "SessionVersion",
            table: "users",
            type: "uuid",
            nullable: false,
            defaultValue: Guid.Empty);

        migrationBuilder.AddColumn<Guid>(
            name: "SessionVersion",
            table: "refresh_tokens",
            type: "uuid",
            nullable: false,
            defaultValue: Guid.Empty);

        migrationBuilder.AddColumn<string>(
            name: "NormalizedEmail",
            table: "users",
            type: "character varying(254)",
            maxLength: 254,
            nullable: false,
            computedColumnSql: "upper(btrim(\"Email\"))",
            stored: true);

        migrationBuilder.Sql("""
            DO $$
            BEGIN
                IF EXISTS (
                    SELECT 1 FROM users GROUP BY "NormalizedEmail" HAVING COUNT(*) > 1
                ) THEN
                    RAISE EXCEPTION 'Resolve duplicate normalized user emails before applying ProtectUserIdentity.';
                END IF;
            END
            $$;
            """);

        migrationBuilder.CreateIndex(
            name: "IX_users_NormalizedEmail",
            table: "users",
            column: "NormalizedEmail",
            unique: true);

        migrationBuilder.DropIndex(name: "IX_users_Email", table: "users");
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Downgrading would remove the account session version used to invalidate credentials.");
}
