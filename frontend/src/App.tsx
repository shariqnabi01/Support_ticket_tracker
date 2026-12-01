import { useEffect, useState } from "react";
import { deleteTicket, getSummary, listTickets, updateTicket } from "./api.ts";
import { SummaryPanel } from "./components/SummaryPanel.tsx";
import { TicketForm } from "./components/TicketForm.tsx";
import { TicketList } from "./components/TicketList.tsx";
import type { Ticket, TicketStatus, TicketSummary } from "./types.ts";

const PAGE_SIZE = 8;

const filters: { value: TicketStatus | ""; label: string }[] = [
  { value: "", label: "All" },
  { value: "open", label: "Open" },
  { value: "in_progress", label: "In progress" },
  { value: "closed", label: "Closed" },
];

export default function App() {
  const [status, setStatus] = useState<TicketStatus | "">("");
  const [searchInput, setSearchInput] = useState("");
  const [search, setSearch] = useState("");
  const [page, setPage] = useState(1);
  const [tickets, setTickets] = useState<Ticket[]>([]);
  const [totalCount, setTotalCount] = useState(0);
  const [totalPages, setTotalPages] = useState(0);
  const [listLoading, setListLoading] = useState(true);
  const [listError, setListError] = useState<string | null>(null);
  const [summary, setSummary] = useState<TicketSummary | null>(null);
  const [summaryLoading, setSummaryLoading] = useState(true);
  const [summaryError, setSummaryError] = useState<string | null>(null);
  const [actionError, setActionError] = useState<string | null>(null);
  const [pendingId, setPendingId] = useState<number | null>(null);
  const [reloadKey, setReloadKey] = useState(0);

  useEffect(() => {
    const handle = window.setTimeout(() => {
      setSearch(searchInput.trim());
      setPage(1);
    }, 300);
    return () => window.clearTimeout(handle);
  }, [searchInput]);

  useEffect(() => {
    let active = true;
    setListLoading(true);
    listTickets({ status, search, page, pageSize: PAGE_SIZE })
      .then((result) => {
        if (!active) return;
        if (result.items.length === 0 && page > 1 && result.totalPages > 0 && page > result.totalPages) {
          setPage(result.totalPages);
          return;
        }
        setTickets(result.items);
        setTotalCount(result.totalCount);
        setTotalPages(result.totalPages);
        setListError(null);
      })
      .catch((error: unknown) => {
        if (!active) return;
        setListError(error instanceof Error ? error.message : "Could not load tickets.");
      })
      .finally(() => {
        if (active) setListLoading(false);
      });
    return () => {
      active = false;
    };
  }, [status, search, page, reloadKey]);

  useEffect(() => {
    let active = true;
    setSummaryLoading(true);
    getSummary()
      .then((result) => {
        if (!active) return;
        setSummary(result);
        setSummaryError(null);
      })
      .catch((error: unknown) => {
        if (!active) return;
        setSummaryError(error instanceof Error ? error.message : "Could not load the summary.");
      })
      .finally(() => {
        if (active) setSummaryLoading(false);
      });
    return () => {
      active = false;
    };
  }, [reloadKey]);

  function refresh() {
    setReloadKey((value) => value + 1);
  }

  async function changeStatus(ticket: Ticket, next: TicketStatus) {
    if (next === ticket.status) return;
    setPendingId(ticket.id);
    setActionError(null);
    setTickets((current) =>
      current.map((item) => (item.id === ticket.id ? { ...item, status: next } : item)),
    );
    try {
      await updateTicket(ticket.id, {
        title: ticket.title,
        description: ticket.description ?? "",
        status: next,
        priority: ticket.priority,
      });
      refresh();
    } catch (error) {
      setActionError(error instanceof Error ? error.message : "Could not update the ticket.");
      refresh();
    } finally {
      setPendingId(null);
    }
  }

  async function removeTicket(ticket: Ticket) {
    setPendingId(ticket.id);
    setActionError(null);
    try {
      await deleteTicket(ticket.id);
      refresh();
    } catch (error) {
      setActionError(error instanceof Error ? error.message : "Could not delete the ticket.");
    } finally {
      setPendingId(null);
    }
  }

  return (
    <div className="page">
      <header className="masthead">
        <div>
          <p className="eyebrow">On-call queue</p>
          <h1>Support desk</h1>
          <p className="mast-copy">Track what is open, what is moving, and what can be closed.</p>
        </div>
        <dl className="mast-stats">
          <div>
            <dt>Open</dt>
            <dd>{summary ? summary.byStatus.open : "–"}</dd>
          </div>
          <div>
            <dt>In progress</dt>
            <dd>{summary ? summary.byStatus.in_progress : "–"}</dd>
          </div>
          <div>
            <dt>High</dt>
            <dd>{summary ? summary.byPriority.high : "–"}</dd>
          </div>
        </dl>
      </header>

      <main>
        <SummaryPanel summary={summary} loading={summaryLoading} error={summaryError} />

        <div className="workspace">
          <div className="queue-column">
            <div className="toolbar">
              <label className="search">
                <span>Search titles</span>
                <input
                  type="search"
                  value={searchInput}
                  placeholder="Printer, billing, login…"
                  onChange={(event) => setSearchInput(event.target.value)}
                />
              </label>
              <div className="filters" role="group" aria-label="Filter by status">
                {filters.map((filter) => (
                  <button
                    key={filter.label}
                    type="button"
                    aria-pressed={status === filter.value}
                    onClick={() => {
                      setStatus(filter.value);
                      setPage(1);
                    }}
                  >
                    {filter.label}
                    {summary && <span className="count">{countFor(summary, filter.value)}</span>}
                  </button>
                ))}
              </div>
            </div>

            <TicketList
              tickets={tickets}
              loading={listLoading}
              error={listError}
              actionError={actionError}
              pendingId={pendingId}
              page={page}
              totalPages={totalPages}
              totalCount={totalCount}
              onRetry={refresh}
              onPageChange={setPage}
              onStatusChange={changeStatus}
              onDelete={removeTicket}
            />
          </div>
          <TicketForm onCreated={refresh} />
        </div>
      </main>
    </div>
  );
}

function countFor(summary: TicketSummary, status: TicketStatus | ""): number {
  if (status === "") {
    return summary.byStatus.open + summary.byStatus.in_progress + summary.byStatus.closed;
  }
  return summary.byStatus[status];
}
