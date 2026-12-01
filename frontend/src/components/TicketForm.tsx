import { useState, type SubmitEvent } from "react";
import { createTicket } from "../api.ts";
import type { TicketDraft, TicketPriority } from "../types.ts";
import { DESCRIPTION_LIMIT, TITLE_LIMIT, validateTicketDraft, type FieldErrors } from "../validation.ts";

interface TicketFormProps {
  onCreated: () => Promise<void> | void;
}

const emptyDraft: TicketDraft = { title: "", description: "", priority: "medium" };

export function TicketForm({ onCreated }: TicketFormProps) {
  const [draft, setDraft] = useState<TicketDraft>(emptyDraft);
  const [errors, setErrors] = useState<FieldErrors>({});
  const [serverError, setServerError] = useState<string | null>(null);
  const [submitting, setSubmitting] = useState(false);

  async function onSubmit(event: SubmitEvent<HTMLFormElement>) {
    event.preventDefault();
    const nextErrors = validateTicketDraft(draft);
    setErrors(nextErrors);
    setServerError(null);
    if (Object.keys(nextErrors).length > 0) return;

    setSubmitting(true);
    try {
      await createTicket(draft);
      setDraft(emptyDraft);
      await onCreated();
    } catch (error) {
      setServerError(error instanceof Error ? error.message : "Could not create the ticket.");
    } finally {
      setSubmitting(false);
    }
  }

  return (
    <section className="panel form-panel" aria-labelledby="new-ticket-heading">
      <h2 id="new-ticket-heading">New ticket</h2>
      <p className="lede">New tickets start as open. Priority is required so the queue stays sortable.</p>
      <form onSubmit={onSubmit} noValidate>
        {serverError && (
          <p className="banner banner-error" role="alert">
            {serverError}
          </p>
        )}
        <label htmlFor="title">
          Title
          <input
            id="title"
            name="title"
            value={draft.title}
            maxLength={TITLE_LIMIT + 20}
            aria-invalid={errors.title ? true : undefined}
            aria-describedby="title-help"
            onChange={(event) => {
              setDraft({ ...draft, title: event.target.value });
              if (errors.title) setErrors({ ...errors, title: undefined });
            }}
          />
        </label>
        <p id="title-help" className={errors.title ? "field-error" : "field-help"}>
          {errors.title ?? `${draft.title.trim().length}/${TITLE_LIMIT}`}
        </p>

        <label htmlFor="description">
          Description
          <textarea
            id="description"
            name="description"
            rows={5}
            value={draft.description}
            aria-invalid={errors.description ? true : undefined}
            aria-describedby="description-help"
            onChange={(event) => {
              setDraft({ ...draft, description: event.target.value });
              if (errors.description) setErrors({ ...errors, description: undefined });
            }}
          />
        </label>
        <p id="description-help" className={errors.description ? "field-error" : "field-help"}>
          {errors.description ?? `Optional. Up to ${DESCRIPTION_LIMIT} characters.`}
        </p>

        <label htmlFor="priority">
          Priority
          <select
            id="priority"
            name="priority"
            value={draft.priority}
            onChange={(event) =>
              setDraft({ ...draft, priority: event.target.value as TicketPriority })
            }
          >
            <option value="low">Low</option>
            <option value="medium">Medium</option>
            <option value="high">High</option>
          </select>
        </label>

        <button type="submit" className="primary" disabled={submitting}>
          {submitting ? "Creating…" : "Create ticket"}
        </button>
      </form>
    </section>
  );
}
