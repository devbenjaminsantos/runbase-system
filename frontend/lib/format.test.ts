import { describe, expect, it } from "vitest";
import { formatBillingDate, formatCurrency, formatDate, getBillingDateState } from "./format";

describe("format helpers", () => {
  it("formats US dollar values consistently", () => {
    expect(formatCurrency(19.9)).toBe("$19.90");
  });

  it("uses a placeholder when a date is absent", () => {
    expect(formatDate(null)).toBe("-");
  });

  it("keeps the stored billing date and changes days at midnight in São Paulo", () => {
    const now = new Date("2026-12-01T01:30:00Z");
    expect(formatBillingDate("2026-11-30")).toBe("11/30/2026");
    expect(getBillingDateState("2026-11-29", now)).toBe("overdue");
    expect(getBillingDateState("2026-11-30", now)).toBe("upcoming");
    expect(getBillingDateState("2026-12-07", now)).toBe("upcoming");
    expect(getBillingDateState("2026-12-08", now)).toBeNull();
    expect(getBillingDateState(null, now)).toBeNull();
  });
});
