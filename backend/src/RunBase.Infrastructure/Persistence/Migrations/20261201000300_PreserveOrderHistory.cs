using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace RunBase.Infrastructure.Persistence.Migrations;

[DbContext(typeof(RunBaseDbContext))]
[Migration("20261201000300_PreserveOrderHistory")]
public sealed class PreserveOrderHistory : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Existing orders keep their recorded stage and amount. The catalog may have changed since then.
        // NOT VALID preserves historical orphans while enforcing the foreign key on new writes.
        migrationBuilder.Sql("""
            ALTER TABLE orders
                ADD COLUMN "PlanId" uuid,
                ADD COLUMN "PlanName" varchar(120),
                ADD COLUMN "Revision" uuid NOT NULL DEFAULT '00000000-0000-0000-0000-000000000000';
            ALTER TABLE orders ALTER COLUMN "Revision" DROP DEFAULT;
            CREATE INDEX "IX_orders_PlanId" ON orders ("PlanId");
            ALTER TABLE orders ADD CONSTRAINT "FK_orders_plans_PlanId"
                FOREIGN KEY ("PlanId") REFERENCES plans ("Id") ON DELETE SET NULL;
            ALTER TABLE orders ADD CONSTRAINT "FK_orders_clients_ClientId"
                FOREIGN KEY ("ClientId") REFERENCES clients ("Id") ON DELETE RESTRICT NOT VALID;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            ALTER TABLE orders DROP CONSTRAINT "FK_orders_clients_ClientId";
            ALTER TABLE orders DROP CONSTRAINT "FK_orders_plans_PlanId";
            DROP INDEX "IX_orders_PlanId";
            ALTER TABLE orders DROP COLUMN "PlanId", DROP COLUMN "PlanName", DROP COLUMN "Revision";
            """);
    }
}
