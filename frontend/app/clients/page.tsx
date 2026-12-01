"use client";

import { useSearchParams } from "next/navigation";
import { FormEvent, Suspense, useEffect, useMemo, useRef, useState } from "react";
import { Edit2, Plus, RefreshCcw, Search, ShieldCheck, Trash2, X } from "lucide-react";
import { ProtectedPage } from "../../components/ProtectedPage";
import { ApiError, apiFetch, getApiErrorDetails } from "../../lib/api";
import { formatBillingDate, getBillingDateState } from "../../lib/format";
import { clientViewRoles, replaceUrlFilter } from "../../lib/navigation";

type ClientStatus = "Active" | "Inactive" | "Suspended";
type PlanStage = "Trial" | "Free" | "Plus" | "Premium";
type DataSource = "Demo" | "Manual" | "Imported";

type ClientRow = {
  id: string;
  name: string;
  maskedEmail: string;
  status: ClientStatus;
  planStage: PlanStage;
  dataSource: DataSource;
  nextBillingAt: string | null;
};

type ClientForm = {
  name: string;
  email: string;
  status: ClientStatus;
  planStage: PlanStage;
  dataSource: DataSource;
  nextBillingAt: string;
};

const emptyForm: ClientForm = {
  name: "",
  email: "",
  status: "Active",
  planStage: "Free",
  dataSource: "Manual",
  nextBillingAt: ""
};
const emptyClients: ClientRow[] = [];
const clientStatuses = ["All", "Active", "Inactive", "Suspended"] as const;

export default function ClientsPage() {
  return (
    <ProtectedPage roles={clientViewRoles} subtitle="Accounts and subscriptions" title="Clients">
      {(user) => (
        <Suspense fallback={<div className="state" role="status">Loading clients</div>}>
          <ClientsTable canManageClients={user.role === "Admin" || user.role === "Manager"} />
        </Suspense>
      )}
    </ProtectedPage>
  );
}

function ClientsTable({ canManageClients }: { canManageClients: boolean }) {
  const searchParams = useSearchParams();
  const [loadedClients, setClients] = useState<ClientRow[] | null>(null);
  const clients = loadedClients ?? emptyClients;
  const [state, setState] = useState<"loading" | "ready" | "error">("loading");
  const [query, setQuery] = useState("");
  const statusFilter = clientStatuses.find((status) => status.toLowerCase() === searchParams.get("status")) ?? "All";
  const billingFilter = searchParams.get("billing");
  const [isFormOpen, setIsFormOpen] = useState(false);
  const [editingClient, setEditingClient] = useState<ClientRow | null>(null);
  const [form, setForm] = useState<ClientForm>(emptyForm);
  const [message, setMessage] = useState<string | null>(null);
  const [formMessage, setFormMessage] = useState<string | null>(null);
  const [isSaving, setIsSaving] = useState(false);
  const [deletingClientId, setDeletingClientId] = useState<string | null>(null);
  const firstField = useRef<HTMLInputElement>(null);
  const formTrigger = useRef<HTMLButtonElement>(null);

  useEffect(() => {
    void loadClients();
  }, []);

  useEffect(() => {
    if (isFormOpen) {
      firstField.current?.focus();
    } else if (!isSaving) {
      formTrigger.current?.focus();
      formTrigger.current = null;
    }
  }, [isFormOpen, isSaving]);

  const filteredClients = useMemo(() => {
    const normalizedQuery = query.trim().toLowerCase();

    return clients.filter((client) => {
      const matchesQuery = !normalizedQuery || [client.name, client.maskedEmail, client.status, client.planStage, client.dataSource]
        .join(" ")
        .toLowerCase()
        .includes(normalizedQuery);
      const matchesStatus = statusFilter === "All" || client.status === statusFilter;

      const matchesBilling = billingFilter !== "overdue" && billingFilter !== "upcoming" ||
        (client.status === "Active" && (client.planStage === "Plus" || client.planStage === "Premium") &&
          getBillingDateState(client.nextBillingAt) === billingFilter);

      return matchesQuery && matchesStatus && matchesBilling;
    });
  }, [billingFilter, clients, query, statusFilter]);

  async function loadClients() {
    setState("loading");

    try {
      const result = await apiFetch<ClientRow[]>("/api/clients");
      setClients(result);
      setState("ready");
    } catch {
      setState("error");
    }
  }

  function openCreateForm(trigger: HTMLButtonElement) {
    formTrigger.current = trigger;
    setEditingClient(null);
    setForm(emptyForm);
    setFormMessage(null);
    setIsFormOpen(true);
  }

  function openEditForm(client: ClientRow, trigger: HTMLButtonElement) {
    formTrigger.current = trigger;
    setEditingClient(client);
    setForm({
      name: client.name,
      email: "",
      status: client.status,
      planStage: client.planStage,
      dataSource: client.dataSource,
      nextBillingAt: client.nextBillingAt?.slice(0, 10) ?? ""
    });
    setFormMessage(null);
    setIsFormOpen(true);
  }

  function closeForm() {
    setIsFormOpen(false);
    setEditingClient(null);
    setForm(emptyForm);
    setFormMessage(null);
  }

  async function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (!canManageClients || isSaving) {
      return;
    }
    setIsSaving(true);
    setFormMessage(null);

    try {
      const payload = {
        name: form.name,
        status: form.status,
        planStage: form.planStage,
        dataSource: form.dataSource,
        nextBillingAt: form.nextBillingAt || null
      };
      const saved = await apiFetch<ClientRow>(editingClient ? `/api/clients/${editingClient.id}` : "/api/clients", {
        method: editingClient ? "PUT" : "POST",
        headers: { "content-type": "application/json" },
        body: JSON.stringify(editingClient ? payload : { ...payload, email: form.email })
      });
      setClients((current) => [...(current ?? []).filter((client) => client.id !== saved.id), saved]
        .sort((first, second) => first.name.localeCompare(second.name)));
      closeForm();
    } catch (error) {
      setFormMessage(getClientErrorMessage(error));
    } finally {
      setIsSaving(false);
    }
  }

  async function handleDelete(client: ClientRow) {
    if (!canManageClients || deletingClientId || !window.confirm(`Delete "${client.name}"?`)) {
      return;
    }
    setMessage(null);
    setDeletingClientId(client.id);

    try {
      await apiFetch<void>(`/api/clients/${client.id}`, {
        method: "DELETE"
      });
      setClients((current) => current?.filter((item) => item.id !== client.id) ?? null);
    } catch (error) {
      setMessage(getClientErrorMessage(error, true));
    } finally {
      setDeletingClientId(null);
    }
  }

  const requiresBillingDate = form.planStage === "Plus" || form.planStage === "Premium";

  if (!loadedClients && state === "loading") {
    return <div className="state" role="status">Loading clients</div>;
  }

  if (!loadedClients && state === "error") {
    return (
      <div className="state state-error" role="alert">
        <p>Unable to load clients.</p>
        <button className="button button-secondary" onClick={() => void loadClients()} type="button">Try again</button>
      </div>
    );
  }

  const isBusy = isSaving || Boolean(deletingClientId) || state === "loading";

  return (
    <div className="clients-page">
      <div className="data-toolbar">
        <div className="data-toolbar-summary">
          <strong>{clients.length} clients</strong>
          <span>Subscription records and billing status</span>
        </div>
        <div className="data-toolbar-actions">
          <label className="search-field">
            <Search aria-hidden size={17} />
            <span className="sr-only">Search clients</span>
            <input
              onChange={(event) => setQuery(event.target.value)}
              placeholder="Search clients"
              type="search"
              value={query}
            />
          </label>
          <button aria-label="Refresh clients" className="icon-button" disabled={isBusy} onClick={() => void loadClients()} title="Refresh clients" type="button">
            <RefreshCcw aria-hidden size={16} />
          </button>
          {canManageClients ? (
            <button className="button" disabled={isBusy} onClick={(event) => openCreateForm(event.currentTarget)} type="button">
              <Plus aria-hidden size={16} />
              <span>New client</span>
            </button>
          ) : null}
        </div>
      </div>

      <div className="segmented-control" aria-label="Filter clients by status">
        {clientStatuses.map((status) => (
          <button
            aria-pressed={statusFilter === status}
            className={statusFilter === status ? "segmented-control-active" : ""}
            key={status}
            onClick={() => replaceUrlFilter("status", status === "All" ? null : status.toLowerCase())}
            type="button"
          >
            {status}
          </button>
        ))}
      </div>

      <label className="field billing-filter">
        <span>Billing</span>
        <select className="input" onChange={(event) => replaceUrlFilter("billing", event.target.value || null)} value={billingFilter === "overdue" || billingFilter === "upcoming" ? billingFilter : ""}>
          <option value="">Any billing date</option>
          <option value="overdue">Overdue billing</option>
          <option value="upcoming">Upcoming billing</option>
        </select>
      </label>
      {state === "error" ? <div className="alert alert-error" role="alert">Unable to refresh clients. The list shows the last loaded data.</div> : null}
      {message ? <div className="alert alert-error" role="alert">{message}</div> : null}

      <div className={`clients-workspace ${isFormOpen ? "clients-workspace-panel-open" : ""}`}>
        <section className="data-table-panel" aria-label="Client records">
          {clients.length === 0 ? (
            <div className="state">No clients have been created yet.</div>
          ) : filteredClients.length === 0 ? (
            <div className="state">No clients match the current filters.</div>
          ) : (
            <div className="table-wrap">
              <table className="table">
                <thead>
                  <tr>
                    <th>Name</th>
                    <th>Email</th>
                    <th>Status</th>
                    <th>Plan</th>
                    <th>Source</th>
                    <th>Next billing</th>
                    {canManageClients ? <th>Actions</th> : null}
                  </tr>
                </thead>
                <tbody>
                  {filteredClients.map((client) => (
                    <tr key={client.id}>
                      <td>
                        <div className="client-identity">
                          <span aria-hidden className="client-avatar">{getInitials(client.name)}</span>
                          <strong>{client.name}</strong>
                        </div>
                      </td>
                      <td><span className="protected-value"><ShieldCheck aria-hidden size={14} /> {client.maskedEmail}</span></td>
                      <td><span className={`status-pill client-status-${client.status.toLowerCase()}`}>{client.status}</span></td>
                      <td><span className={`plan-badge plan-badge-${client.planStage.toLowerCase()}`}>{client.planStage}</span></td>
                      <td><span className="source-label">{client.dataSource}</span></td>
                      <td><BillingDate value={client.nextBillingAt} /></td>
                      {canManageClients ? <td>
                        <div className="row-actions">
                          <button aria-label={`Edit client ${client.name}`} className="icon-button" disabled={isBusy} onClick={(event) => openEditForm(client, event.currentTarget)} title="Edit client" type="button">
                            <Edit2 aria-hidden size={16} />
                          </button>
                          <button aria-label={`Delete client ${client.name}`} className="icon-button danger-button" disabled={isBusy} onClick={() => void handleDelete(client)} title="Delete client" type="button">
                            <Trash2 aria-hidden size={16} />
                          </button>
                        </div>
                      </td> : null}
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </section>

        {canManageClients && isFormOpen ? (
          <aside className="detail-panel client-detail-panel" aria-labelledby="client-panel-title">
            <form onSubmit={handleSubmit}>
              <div className="detail-panel-header">
                <div>
                  <span className="dashboard-kicker">Client record</span>
                  <h2 id="client-panel-title">{editingClient ? "Edit client" : "New client"}</h2>
                </div>
                <button aria-label="Close client panel" className="icon-button" disabled={isSaving} onClick={closeForm} title="Close" type="button">
                  <X aria-hidden size={16} />
                </button>
              </div>
              {editingClient ? (
                <div className="protected-note">
                  <ShieldCheck aria-hidden size={16} />
                  <span>Stored email remains protected and unchanged: {editingClient.maskedEmail}</span>
                </div>
              ) : null}
              <div className="detail-panel-fields">
                <div className="field">
                  <label htmlFor="client-name">Name</label>
                  <input className="input" id="client-name" maxLength={120} minLength={2} onChange={(event) => setForm({ ...form, name: event.target.value })} ref={firstField} required value={form.name} />
                </div>
                {!editingClient ? (
                  <div className="field">
                    <label htmlFor="client-email">Email</label>
                    <input className="input" id="client-email" onChange={(event) => setForm({ ...form, email: event.target.value })} required type="email" value={form.email} />
                  </div>
                ) : null}
                <div className="field">
                  <label htmlFor="client-status">Status</label>
                  <select className="input" id="client-status" onChange={(event) => setForm({ ...form, status: event.target.value as ClientStatus })} value={form.status}>
                    <option value="Active">Active</option><option value="Inactive">Inactive</option><option value="Suspended">Suspended</option>
                  </select>
                </div>
                <div className="field">
                  <label htmlFor="client-plan">Plan</label>
                  <select className="input" id="client-plan" onChange={(event) => setForm({ ...form, planStage: event.target.value as PlanStage })} value={form.planStage}>
                    <option value="Trial">Trial</option><option value="Free">Free</option><option value="Plus">Plus</option><option value="Premium">Premium</option>
                  </select>
                </div>
                <div className="field">
                  <label htmlFor="client-source">Source</label>
                  <select className="input" id="client-source" onChange={(event) => setForm({ ...form, dataSource: event.target.value as DataSource })} value={form.dataSource}>
                    <option value="Manual">Manual</option><option value="Demo">Demo</option><option value="Imported">Imported</option>
                  </select>
                </div>
                <div className="field">
                  <label htmlFor="client-billing">Next billing</label>
                  <input className="input" id="client-billing" onChange={(event) => setForm({ ...form, nextBillingAt: event.target.value })} required={requiresBillingDate} type="date" value={form.nextBillingAt} />
                </div>
              </div>
              {formMessage ? <div className="alert alert-error" role="alert">{formMessage}</div> : null}
              <div className="detail-panel-actions">
                <button className="button button-secondary" disabled={isSaving} onClick={closeForm} type="button">Cancel</button>
                <button className="button" disabled={isBusy} type="submit">{isSaving ? "Saving" : "Save client"}</button>
              </div>
            </form>
          </aside>
        ) : null}
      </div>
    </div>
  );
}

function BillingDate({ value }: { value: string | null }) {
  if (!value) {
    return <span className="billing-date billing-date-empty">Not scheduled</span>;
  }

  const state = getBillingDateState(value);
  return <span className={`billing-date ${state === "overdue" ? "billing-date-overdue" : state === "upcoming" ? "billing-date-soon" : ""}`}>{formatBillingDate(value)}</span>;
}

function getInitials(name: string): string {
  return name.split(" ").filter(Boolean).slice(0, 2).map((part) => part[0]).join("").toUpperCase();
}

function getClientErrorMessage(error: unknown, deleting = false): string {
  if (error instanceof ApiError) {
    const details = getApiErrorDetails(error);
    if (details) {
      return details;
    }

    if (error.status === 409) {
      return deleting ? "This client has order history. Update the client status to Inactive instead." : "Email already exists.";
    }

    if (error.status === 400) {
      return "Check the client details and try again.";
    }

    if (error.status === 403) {
      return "Permission denied.";
    }
  }

  return deleting ? "Unable to delete client." : "Unable to save client.";
}
