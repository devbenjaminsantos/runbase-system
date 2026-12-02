"use client";

import { useSearchParams } from "next/navigation";
import { FormEvent, Suspense, useEffect, useMemo, useState } from "react";
import { Edit2, Plus, RefreshCcw, Search, ShieldCheck, Trash2, X } from "lucide-react";
import { ProtectedPage } from "../../components/ProtectedPage";
import { ApiError, apiFetch, getApiErrorDetails } from "../../lib/api";
import { formatCurrency } from "../../lib/format";
import { replaceUrlFilter } from "../../lib/navigation";

type PlanStage = "Trial" | "Free" | "Plus" | "Premium";
type OrderStatus = "Pending" | "Processing" | "Completed" | "Cancelled";

type OrderRow = {
  id: string;
  clientId: string;
  planId: string | null;
  planName: string | null;
  planStage: PlanStage;
  status: OrderStatus;
  finalAmount: number;
};

type ClientRow = {
  id: string;
  name: string;
  maskedEmail: string;
};

type OrderForm = {
  clientId: string;
  planId: string;
  status: OrderStatus;
  finalAmount: string;
};

type CatalogPlan = {
  id: string;
  name: string;
  stage: PlanStage;
  price: number;
};

async function loadOrderCatalog(): Promise<CatalogPlan[]> {
  try {
    return await apiFetch<CatalogPlan[]>("/api/orders/catalog");
  } catch (error) {
    if (!(error instanceof ApiError) || error.status !== 404) {
      throw error;
    }

    const legacyPlans = await apiFetch<(CatalogPlan & { isActive: boolean })[]>("/api/plans");
    return legacyPlans.filter((plan) => plan.isActive);
  }
}

const orderStatuses = ["Pending", "Processing", "Completed", "Cancelled"] as const;
const emptyOrders: OrderRow[] = [];

const emptyForm: OrderForm = {
  clientId: "",
  planId: "",
  status: "Pending",
  finalAmount: ""
};

export default function OrdersPage() {
  return (
    <ProtectedPage roles={["Admin", "Manager", "Support"]} subtitle="Commercial activity" title="Orders">
      {(user) => (
        <Suspense fallback={<div className="state" role="status">Loading orders</div>}>
          <OrdersTable canManageOrders={user.role === "Admin" || user.role === "Manager"} />
        </Suspense>
      )}
    </ProtectedPage>
  );
}

function OrdersTable({ canManageOrders }: { canManageOrders: boolean }) {
  const searchParams = useSearchParams();
  const [loadedOrders, setOrders] = useState<OrderRow[] | null>(null);
  const orders = loadedOrders ?? emptyOrders;
  const [clients, setClients] = useState<ClientRow[]>([]);
  const [catalog, setCatalog] = useState<CatalogPlan[] | null>(null);
  const [state, setState] = useState<"loading" | "ready" | "error">("loading");
  const [query, setQuery] = useState("");
  const requestedStatus = searchParams.get("status") ?? "";
  const statusFilter = requestedStatus === "open" || orderStatuses.some((status) => status.toLowerCase() === requestedStatus)
    ? requestedStatus
    : "all";
  const [isFormOpen, setIsFormOpen] = useState(false);
  const [editingOrder, setEditingOrder] = useState<OrderRow | null>(null);
  const [form, setForm] = useState<OrderForm>(emptyForm);
  const [message, setMessage] = useState<string | null>(null);
  const [isSaving, setIsSaving] = useState(false);
  const [pendingOrderId, setPendingOrderId] = useState<string | null>(null);

  useEffect(() => {
    void loadData();
  }, []);

  const clientById = useMemo(() => {
    return new Map(clients.map((client) => [client.id, client]));
  }, [clients]);

  const filteredOrders = useMemo(() => {
    const normalizedQuery = query.trim().toLowerCase();

    return orders.filter((order) => {
      const client = clientById.get(order.clientId);
      const matchesQuery = !normalizedQuery || [
        client?.name ?? order.clientId,
        client?.maskedEmail ?? "",
        order.planName ?? order.planStage,
        order.status,
        String(order.finalAmount)
      ]
        .join(" ")
        .toLowerCase()
        .includes(normalizedQuery);
      const matchesStatus = statusFilter === "open"
        ? isOpen(order)
        : statusFilter === "all" || order.status.toLowerCase() === statusFilter;

      return matchesQuery && matchesStatus;
    });
  }, [clientById, orders, query, statusFilter]);

  async function loadData() {
    setState("loading");

    try {
      const [ordersResult, clientsResult, catalogResult] = await Promise.all([
        apiFetch<OrderRow[]>("/api/orders"),
        apiFetch<ClientRow[]>("/api/clients"),
        canManageOrders ? loadOrderCatalog().catch(() => null) : null
      ]);
      setOrders(ordersResult);
      setClients(clientsResult);
      setCatalog(catalogResult);
      setState("ready");
    } catch {
      setState("error");
    }
  }

  function openCreateForm() {
    setEditingOrder(null);
    setForm({
      ...emptyForm,
      clientId: clients[0]?.id ?? ""
    });
    setMessage(null);
    setIsFormOpen(true);
  }

  function openEditForm(order: OrderRow) {
    setEditingOrder(order);
    const selectedPlan = catalog?.find((plan) =>
      order.planId ? plan.id === order.planId : plan.stage === order.planStage
    );
    setForm({
      clientId: order.clientId,
      planId: selectedPlan?.id ?? "",
      status: order.status,
      finalAmount: String(order.finalAmount)
    });
    setMessage(null);
    setIsFormOpen(true);
  }

  function closeForm() {
    setIsFormOpen(false);
    setEditingOrder(null);
    setForm(emptyForm);
    setMessage(null);
  }

  async function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (isSaving || !canManageOrders) {
      return;
    }
    const selectedPlan = catalog?.find((plan) => plan.id === form.planId);
    if (!selectedPlan) {
      setMessage("Select an active plan.");
      return;
    }
    setIsSaving(true);
    setMessage(null);

    try {
      const payload = {
        clientId: form.clientId,
        planId: selectedPlan.id,
        // The previous API sends and accepts the stage until its catalog is deployed.
        planStage: selectedPlan.stage,
        status: form.status,
        finalAmount: Number(form.finalAmount)
      };

      const saved = await apiFetch<OrderRow>(editingOrder ? `/api/orders/${editingOrder.id}` : "/api/orders", {
        method: editingOrder ? "PUT" : "POST",
        headers: { "content-type": "application/json" },
        body: JSON.stringify(payload)
      });
      setOrders((current) => editingOrder
        ? (current ?? []).map((order) => order.id === saved.id ? saved : order)
        : [saved, ...(current ?? [])]);
      closeForm();
    } catch (error) {
      setMessage(getOrderErrorMessage(error));
    } finally {
      setIsSaving(false);
    }
  }

  async function handleStatusChange(order: OrderRow, status: OrderStatus) {
    if (pendingOrderId || !isOpen(order) || status === order.status) {
      return;
    }
    setPendingOrderId(order.id);
    setMessage(null);

    try {
      const saved = await apiFetch<OrderRow>(`/api/orders/${order.id}/status`, {
        method: "PATCH",
        headers: {
          "content-type": "application/json"
        },
        body: JSON.stringify({ status })
      });
      setOrders((current) => current?.map((item) => item.id === order.id ? saved : item) ?? null);
    } catch (error) {
      setMessage(getOrderErrorMessage(error));
    } finally {
      setPendingOrderId(null);
    }
  }

  async function handleDelete(order: OrderRow) {
    if (pendingOrderId || !canManageOrders || !isOpen(order) || !window.confirm("Delete this order?")) {
      return;
    }
    setPendingOrderId(order.id);
    setMessage(null);

    try {
      await apiFetch<void>(`/api/orders/${order.id}`, {
        method: "DELETE"
      });
      setOrders((current) => current?.filter((item) => item.id !== order.id) ?? null);
    } catch (error) {
      setMessage(getOrderErrorMessage(error, true));
    } finally {
      setPendingOrderId(null);
    }
  }

  if (!loadedOrders && state === "loading") {
    return <div className="state" role="status">Loading orders</div>;
  }

  if (!loadedOrders && state === "error") {
    return (
      <div className="state state-error" role="alert">
        <p>Unable to load orders.</p>
        <button className="button button-secondary" onClick={() => void loadData()} type="button">Try again</button>
      </div>
    );
  }

  const isBusy = isSaving || Boolean(pendingOrderId) || state === "loading";
  const canSelectPlan = Boolean(catalog?.length);
  const openOrders = orders.filter(isOpen).length;

  return (
    <div className="orders-page">
      <div className="data-toolbar">
        <div className="data-toolbar-summary">
          <strong>{orders.length} orders</strong>
          <span>{openOrders} awaiting resolution or completion</span>
        </div>
        <div className="data-toolbar-actions">
          <label className="search-field">
            <Search aria-hidden size={17} />
            <span className="sr-only">Search orders</span>
            <input onChange={(event) => setQuery(event.target.value)} placeholder="Search orders" type="search" value={query} />
          </label>
          <button aria-label="Refresh orders" className="icon-button" disabled={isBusy} onClick={() => void loadData()} title="Refresh orders" type="button">
            <RefreshCcw aria-hidden size={16} />
          </button>
          {canManageOrders ? (
            <button className="button" disabled={isBusy || clients.length === 0 || !canSelectPlan} onClick={openCreateForm} type="button">
              <Plus aria-hidden size={16} />
              <span>New order</span>
            </button>
          ) : null}
        </div>
      </div>

      <div className="segmented-control" aria-label="Filter orders by status">
        {(["All", "Open", ...orderStatuses] as const).map((status) => (
          <button
            aria-pressed={statusFilter === status.toLowerCase()}
            className={statusFilter === status.toLowerCase() ? "segmented-control-active" : ""}
            key={status}
            onClick={() => replaceUrlFilter("status", status === "All" ? null : status.toLowerCase())}
            type="button"
          >
            {status}
          </button>
        ))}
      </div>

      {canManageOrders && clients.length === 0 ? <div className="state">Create a client before creating orders.</div> : null}
      {canManageOrders && catalog?.length === 0 ? <div className="state">Activate a plan before creating or editing orders.</div> : null}
      {canManageOrders && catalog === null ? <div className="alert alert-error" role="alert">Unable to load the plan catalog. Refresh orders to retry.</div> : null}
      {state === "error" ? <div className="alert alert-error" role="alert">Unable to refresh orders. The list shows the last loaded data.</div> : null}
      {message ? <div className="alert alert-error" role="alert">{message}</div> : null}

      <div className={`orders-workspace ${isFormOpen ? "orders-workspace-panel-open" : ""}`}>
        <section className="data-table-panel" aria-label="Order records">
          {orders.length === 0 ? (
            <div className="state">No orders have been recorded yet.</div>
          ) : filteredOrders.length === 0 ? (
            <div className="state">No orders match the current filters.</div>
          ) : (
            <div className="table-wrap">
              <table className="table">
                <thead>
                  <tr>
                    <th>Client</th>
                    <th>Plan</th>
                    <th>Status</th>
                    <th>Amount</th>
                    {canManageOrders ? <th>Actions</th> : null}
                  </tr>
                </thead>
                <tbody>
                  {filteredOrders.map((order) => {
                    const client = clientById.get(order.clientId);

                    return (
                      <tr key={order.id}>
                        <td>
                          <div className="order-client">
                            <strong>{client?.name ?? "Client unavailable"}</strong>
                            {client ? <span className="protected-value"><ShieldCheck aria-hidden size={13} /> {client.maskedEmail}</span> : <span className="order-id">{order.clientId}</span>}
                          </div>
                        </td>
                        <td><span className={`plan-badge plan-badge-${order.planStage.toLowerCase()}`}>{order.planName ?? order.planStage}</span></td>
                        <td>
                          <select aria-label={`Status for ${client?.name ?? "order"}`} className={`input table-select order-status-select order-status-${order.status.toLowerCase()}`} disabled={isBusy || !isOpen(order)} onChange={(event) => void handleStatusChange(order, event.target.value as OrderStatus)} value={order.status}>
                            {orderStatuses.map((status) => <option key={status} value={status}>{status}</option>)}
                          </select>
                        </td>
                        <td><span className="order-amount">{formatCurrency(order.finalAmount)}</span></td>
                        {canManageOrders ? (
                          <td>
                            {isOpen(order) ? <div className="row-actions">
                              <button aria-label={`Edit order for ${client?.name ?? "client"}`} className="icon-button" disabled={isBusy || !canSelectPlan} onClick={() => openEditForm(order)} title="Edit order" type="button">
                                <Edit2 aria-hidden size={16} />
                              </button>
                              <button aria-label={`Delete order for ${client?.name ?? "client"}`} className="icon-button danger-button" disabled={isBusy} onClick={() => void handleDelete(order)} title="Delete order" type="button">
                                <Trash2 aria-hidden size={16} />
                              </button>
                            </div> : null}
                          </td>
                        ) : null}
                      </tr>
                    );
                  })}
                </tbody>
              </table>
            </div>
          )}
        </section>

        {canManageOrders && isFormOpen ? (
          <aside className="detail-panel order-detail-panel" aria-labelledby="order-panel-title">
            <form onSubmit={handleSubmit}>
              <div className="detail-panel-header">
                <div>
                  <span className="dashboard-kicker">Order record</span>
                  <h2 id="order-panel-title">{editingOrder ? "Edit order" : "New order"}</h2>
                </div>
                <button aria-label="Close order panel" className="icon-button" disabled={isSaving} onClick={closeForm} title="Close" type="button">
                  <X aria-hidden size={16} />
                </button>
              </div>
              <div className="detail-panel-fields">
                <div className="field">
                  <label htmlFor="order-client">Client</label>
                  <select className="input" id="order-client" onChange={(event) => setForm({ ...form, clientId: event.target.value })} required value={form.clientId}>
                    {clients.map((client) => (
                      <option key={client.id} value={client.id}>{client.name} ({client.maskedEmail})</option>
                    ))}
                  </select>
                </div>
                <div className="field">
                  <label htmlFor="order-plan">Plan</label>
                  <select className="input" id="order-plan" onChange={(event) => {
                    const plan = catalog?.find((item) => item.id === event.target.value);
                    setForm({ ...form, planId: plan?.id ?? "", finalAmount: editingOrder ? form.finalAmount : String(plan?.price ?? "") });
                  }} required value={form.planId}>
                    <option value="">Select an active plan</option>
                    {catalog?.map((plan) => <option key={plan.id} value={plan.id}>{plan.name} ({plan.stage})</option>)}
                  </select>
                </div>
                <div className="field">
                  <label htmlFor="order-status">Status</label>
                  <select className="input" id="order-status" onChange={(event) => setForm({ ...form, status: event.target.value as OrderStatus })} value={form.status}>
                    <option value="Pending">Pending</option>
                    <option value="Processing">Processing</option>
                    <option value="Completed">Completed</option>
                    <option value="Cancelled">Cancelled</option>
                  </select>
                </div>
                <div className="field">
                  <label htmlFor="order-amount">Final amount</label>
                  <input className="input" id="order-amount" min={0} onChange={(event) => setForm({ ...form, finalAmount: event.target.value })} required step="0.01" type="number" value={form.finalAmount} />
                </div>
              </div>
              <div className="detail-panel-actions">
                <button className="button button-secondary" disabled={isSaving} onClick={closeForm} type="button">Cancel</button>
                <button className="button" disabled={isBusy || !canSelectPlan} type="submit">{isSaving ? "Saving" : "Save order"}</button>
              </div>
            </form>
          </aside>
        ) : null}
      </div>
    </div>
  );
}

function isOpen(order: OrderRow): boolean {
  return order.status === "Pending" || order.status === "Processing";
}

function getOrderErrorMessage(error: unknown, deleting = false): string {
  if (error instanceof ApiError) {
    const details = getApiErrorDetails(error);
    if (details) {
      return details;
    }

    if (error.status === 409) {
      return "The order or plan changed. Refresh orders before trying again.";
    }

    if (error.status === 400) {
      return "Invalid order amount or status transition.";
    }

    if (error.status === 403) {
      return "Permission denied.";
    }

    if (error.status === 404) {
      return "Client or order was not found.";
    }
  }

  return deleting ? "Unable to delete order." : "Unable to save order.";
}
