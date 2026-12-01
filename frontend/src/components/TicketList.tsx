import { useState } from "react";
import type { Ticket, TicketStatus } from "../types.ts";

interface TicketListProps {
  tickets: Ticket[];
  loading: boolean;
  error: string | null;
  actionError: string | null;
  pendingId: number | null;
  page: number;
  totalPages: number;
  totalCount: number;
  onRetry: () => void;
  onPageChange: (page: number) => void;
  onStatusChange: (ticket: Ticket, status: TicketStatus) => void;
  onDelete: (ticket: Ticket) => void;
}

const statuses: { value: TicketStatus; label: string }[] = [
  { value: "open", label: "Open" },
  { value: "in_progress", label: "In progress" },
  { value: "closed", label: "Closed" },
];

export function TicketList({
  tickets,
  loading,
  error,
  actionError,
  pendingId,
  page,
  totalPages,
  totalCount,
  onRetry,
  onPageChange,
  onStatusChange,
  onDelete,
}: TicketListProps) {
  const [confirmId, setConfirmId] = useState<number | null>(null);

  return (
    <section className="panel queue" aria-labelledby="queue-heading" aria-busy={loading}>
      <div className="section-heading">
        <h2 id="queue-heading">Tickets</h2>
        <span className="hint">{loading ? "Loading…" : `${totalCount} in this view`}</span>
      </div>

      {error && (
        <div className="banner banner-error" role="alert">
          <p>{error}</p>
          <button type="button" onClick={onRetry}>
            Retry
          </button>
        </div>
      )}
      {actionError && (
        <p className="banner banner-error" role="alert">
          {actionError}
        </p>
      )}

      {!error && tickets.length === 0 && !loading && (
        <p className="empty">No tickets match this view. Create one, or clear the search.</p>
      )}

      <ul className="tickets">
        {tickets.map((ticket) => (
          <li key={ticket.id} className="ticket">
            <div className="ticket-main">
              <div className="ticket-title-row">
                <span className="ticket-id">#{ticket.id}</span>
                <h3>{ticket.title}</h3>
                <span className={`pill priority-${ticket.priority}`}>{labelPriority(ticket.priority)}</span>
              </div>
              {ticket.description && <p className="ticket-description">{ticket.description}</p>}
              <p className="ticket-meta">Opened {formatWhen(ticket.createdAt)}</p>
            </div>
            <div className="ticket-actions">
              <label>
                Status
                <select
                  aria-label={`Status for ${ticket.title}`}
                  value={ticket.status}
                  disabled={pendingId === ticket.id}
                  onChange={(event) => onStatusChange(ticket, event.target.value as TicketStatus)}
                >
                  {statuses.map((status) => (
                    <option key={status.value} value={status.value}>
                      {status.label}
                    </option>
                  ))}
                </select>
              </label>
              {confirmId === ticket.id ? (
                <div className="confirm">
                  <span>Delete this ticket?</span>
                  <button
                    type="button"
                    className="danger"
                    disabled={pendingId === ticket.id}
                    onClick={() => {
                      setConfirmId(null);
                      onDelete(ticket);
                    }}
                  >
                    Delete
                  </button>
                  <button type="button" onClick={() => setConfirmId(null)}>
                    Keep
                  </button>
                </div>
              ) : (
                <button
                  type="button"
                  className="ghost"
                  disabled={pendingId === ticket.id}
                  onClick={() => setConfirmId(ticket.id)}
                >
                  Delete
                </button>
              )}
            </div>
          </li>
        ))}
      </ul>

      {totalPages > 1 && (
        <div className="pager">
          <button type="button" disabled={page <= 1} onClick={() => onPageChange(page - 1)}>
            Previous
          </button>
          <span>
            Page {page} of {totalPages}
          </span>
          <button type="button" disabled={page >= totalPages} onClick={() => onPageChange(page + 1)}>
            Next
          </button>
        </div>
      )}
    </section>
  );
}

function labelPriority(priority: Ticket["priority"]): string {
  return priority.charAt(0).toUpperCase() + priority.slice(1);
}

function formatWhen(value: string): string {
  const date = new Date(value);
  if (Number.isNaN(date.getTime())) return value;
  return date.toLocaleString(undefined, { dateStyle: "medium", timeStyle: "short" });
}
