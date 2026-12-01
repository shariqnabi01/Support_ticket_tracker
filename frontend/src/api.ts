import type { PagedTickets, Ticket, TicketStatus, TicketSummary, TicketWrite } from "./types.ts";

const baseUrl = import.meta.env.VITE_API_URL ?? "";

export class ApiError extends Error {
  readonly status: number;

  constructor(message: string, status: number) {
    super(message);
    this.name = "ApiError";
    this.status = status;
  }
}

export function listTickets(params: {
  status: TicketStatus | "";
  search: string;
  page: number;
  pageSize: number;
}): Promise<PagedTickets> {
  const query = new URLSearchParams();
  if (params.status) query.set("status", params.status);
  if (params.search) query.set("search", params.search);
  query.set("page", String(params.page));
  query.set("pageSize", String(params.pageSize));
  return request<PagedTickets>(`/api/tickets?${query.toString()}`);
}

export function getSummary(): Promise<TicketSummary> {
  return request<TicketSummary>("/api/tickets/summary");
}

export function createTicket(body: {
  title: string;
  description: string;
  priority: TicketWrite["priority"];
}): Promise<Ticket> {
  return request<Ticket>("/api/tickets", {
    method: "POST",
    body: JSON.stringify({
      title: body.title.trim(),
      description: body.description.trim(),
      priority: body.priority,
    }),
  });
}

export function updateTicket(id: number, body: TicketWrite): Promise<Ticket> {
  return request<Ticket>(`/api/tickets/${id}`, {
    method: "PUT",
    body: JSON.stringify({
      ...body,
      description: body.description.trim(),
    }),
  });
}

export function deleteTicket(id: number): Promise<void> {
  return request<void>(`/api/tickets/${id}`, { method: "DELETE" });
}

async function request<T>(path: string, init?: RequestInit): Promise<T> {
  let response: Response;
  try {
    response = await fetch(`${baseUrl}${path}`, {
      ...init,
      headers: {
        Accept: "application/json",
        ...(init?.body ? { "Content-Type": "application/json" } : {}),
        ...init?.headers,
      },
    });
  } catch {
    throw new ApiError("Could not reach the API. Check that it is running.", 0);
  }

  if (response.status === 204) return undefined as T;

  if (!response.ok) {
    throw new ApiError(await readProblem(response), response.status);
  }

  return (await response.json()) as T;
}

async function readProblem(response: Response): Promise<string> {
  const text = await response.text();
  if (!text) return response.statusText || "The request failed.";

  try {
    const body = JSON.parse(text) as {
      title?: string;
      detail?: string;
      errors?: Record<string, string[]>;
    };
    const fieldErrors = body.errors ? Object.values(body.errors).flat() : [];
    if (fieldErrors.length > 0) return fieldErrors.join(" ");
    return body.detail || body.title || response.statusText || "The request failed.";
  } catch {
    return text;
  }
}
