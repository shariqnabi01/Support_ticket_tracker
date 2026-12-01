import type { TicketSummary } from "../types.ts";

interface SummaryPanelProps {
  summary: TicketSummary | null;
  loading: boolean;
  error: string | null;
}

export function SummaryPanel({ summary, loading, error }: SummaryPanelProps) {
  return (
    <section className="summary" aria-labelledby="summary-heading">
      <div className="section-heading">
        <h2 id="summary-heading">Queue summary</h2>
        {loading && <span className="hint">Updating…</span>}
      </div>
      {error && (
        <p className="banner banner-error" role="alert">
          {error}
        </p>
      )}
      {summary && (
        <div className="summary-grid">
          <BarGroup
            title="By status"
            rows={[
              { label: "Open", value: summary.byStatus.open, tone: "open" },
              { label: "In progress", value: summary.byStatus.in_progress, tone: "progress" },
              { label: "Closed", value: summary.byStatus.closed, tone: "closed" },
            ]}
          />
          <BarGroup
            title="By priority"
            rows={[
              { label: "Low", value: summary.byPriority.low, tone: "low" },
              { label: "Medium", value: summary.byPriority.medium, tone: "medium" },
              { label: "High", value: summary.byPriority.high, tone: "high" },
            ]}
          />
        </div>
      )}
    </section>
  );
}

function BarGroup({
  title,
  rows,
}: {
  title: string;
  rows: { label: string; value: number; tone: string }[];
}) {
  const max = Math.max(...rows.map((row) => row.value), 1);
  return (
    <div>
      <h3>{title}</h3>
      <ul className="bars">
        {rows.map((row) => (
          <li key={row.label}>
            <div className="bar-label">
              <span>{row.label}</span>
              <span>{row.value}</span>
            </div>
            <div className="bar-track" aria-hidden="true">
              <div
                className={`bar-fill tone-${row.tone}`}
                style={{ width: `${Math.round((row.value / max) * 100)}%` }}
              />
            </div>
            <span className="sr-only">
              {row.label}: {row.value}
            </span>
          </li>
        ))}
      </ul>
    </div>
  );
}
