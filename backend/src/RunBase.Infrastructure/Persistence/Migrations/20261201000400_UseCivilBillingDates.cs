using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace RunBase.Infrastructure.Persistence.Migrations;

[DbContext(typeof(RunBaseDbContext))]
[Migration("20261201000400_UseCivilBillingDates")]
public sealed class UseCivilBillingDates : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // The old browser client encoded the selected calendar date as midnight UTC.
        migrationBuilder.Sql("""
            ALTER TABLE clients ALTER COLUMN "NextBillingAt" TYPE date
                USING ("NextBillingAt" AT TIME ZONE 'UTC')::date;
            ALTER TABLE plans ALTER COLUMN "NextBillingAt" TYPE date
                USING ("NextBillingAt" AT TIME ZONE 'UTC')::date;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            ALTER TABLE clients ALTER COLUMN "NextBillingAt" TYPE timestamptz
                USING "NextBillingAt"::timestamp AT TIME ZONE 'UTC';
            ALTER TABLE plans ALTER COLUMN "NextBillingAt" TYPE timestamptz
                USING "NextBillingAt"::timestamp AT TIME ZONE 'UTC';
            """);
    }
}
