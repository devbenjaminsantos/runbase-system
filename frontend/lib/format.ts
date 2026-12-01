const currencyFormatter = new Intl.NumberFormat("en-US", {
  style: "currency",
  currency: "USD"
});

const dateFormatter = new Intl.DateTimeFormat("en-US");
const billingDateFormatter = new Intl.DateTimeFormat("en-US", { timeZone: "UTC" });
const billingTodayFormatter = new Intl.DateTimeFormat("en-US", {
  timeZone: "America/Sao_Paulo",
  year: "numeric",
  month: "2-digit",
  day: "2-digit"
});

const dateTimeFormatter = new Intl.DateTimeFormat("en-US", {
  dateStyle: "medium",
  timeStyle: "short"
});

export function formatCurrency(value: number): string {
  return currencyFormatter.format(value);
}

export function formatDate(value: string | null): string {
  return value ? dateFormatter.format(new Date(value)) : "-";
}

export function formatDateTime(value: string): string {
  return dateTimeFormatter.format(new Date(value));
}

export function formatBillingDate(value: string): string {
  return billingDateFormatter.format(new Date(`${value.slice(0, 10)}T00:00:00Z`));
}

export function getBillingDateState(value: string | null, now = new Date()): "overdue" | "upcoming" | null {
  if (!value) {
    return null;
  }

  const date = value.slice(0, 10);
  const { year, month, day } = Object.fromEntries(billingTodayFormatter.formatToParts(now).map(({ type, value }) => [type, value]));
  const today = `${year}-${month}-${day}`;
  const nextWeek = new Date(`${today}T00:00:00Z`);
  nextWeek.setUTCDate(nextWeek.getUTCDate() + 7);

  if (date < today) {
    return "overdue";
  }
  return date <= nextWeek.toISOString().slice(0, 10) ? "upcoming" : null;
}
