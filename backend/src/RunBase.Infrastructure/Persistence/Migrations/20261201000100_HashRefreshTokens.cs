using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace RunBase.Infrastructure.Persistence.Migrations;

[DbContext(typeof(RunBaseDbContext))]
[Migration("20261201000100_HashRefreshTokens")]
public sealed class HashRefreshTokens : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.RenameColumn(
            name: "Value",
            table: "refresh_tokens",
            newName: "TokenHash");

        migrationBuilder.Sql("""
            UPDATE refresh_tokens
            SET "TokenHash" = encode(sha256(convert_to("TokenHash", 'UTF8')), 'hex');
            """);

        migrationBuilder.AlterColumn<string>(
            name: "TokenHash",
            table: "refresh_tokens",
            type: "character varying(64)",
            maxLength: 64,
            nullable: false,
            oldClrType: typeof(string),
            oldType: "character varying(256)",
            oldMaxLength: 256);
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Refresh tokens are stored as one-way hashes and the prior schema cannot be restored without a backup.");
}
