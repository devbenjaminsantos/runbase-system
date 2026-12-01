import type { NavItem, UserRole } from "./types";

export const clientViewRoles: UserRole[] = ["Admin", "Manager", "Support"];

export const navItems: NavItem[] = [
  { href: "/dashboard", label: "Dashboard", roles: ["Admin", "Manager", "Support", "Viewer"] },
  { href: "/users", label: "Users", roles: ["Admin"] },
  { href: "/clients", label: "Clients", roles: clientViewRoles },
  { href: "/plans", label: "Plans", roles: ["Admin", "Manager"] },
  { href: "/orders", label: "Orders", roles: ["Admin", "Manager", "Support"] },
  { href: "/settings", label: "Settings", roles: ["Admin", "Manager", "Support", "Viewer"] }
];

export function canAccess(role: UserRole, item: NavItem): boolean {
  return item.roles.includes(role);
}

export function canAccessPage(role: UserRole, href: string): boolean {
  return navItems.some((item) => item.href === href && canAccess(role, item));
}

export function replaceUrlFilter(key: string, value: string | null): void {
  const url = new URL(window.location.href);
  if (value) {
    url.searchParams.set(key, value);
  } else {
    url.searchParams.delete(key);
  }
  window.history.replaceState(null, "", url);
}
