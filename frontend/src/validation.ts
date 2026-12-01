import type { TicketDraft } from "./types.ts";

export const TITLE_LIMIT = 120;
export const DESCRIPTION_LIMIT = 4000;

export interface FieldErrors {
  title?: string;
  description?: string;
}

export function validateTicketDraft(draft: TicketDraft): FieldErrors {
  const errors: FieldErrors = {};
  const title = draft.title.trim();

  if (!title) {
    errors.title = "Title is required.";
  } else if (title.length > TITLE_LIMIT) {
    errors.title = `Title must be at most ${TITLE_LIMIT} characters.`;
  }

  if (draft.description.trim().length > DESCRIPTION_LIMIT) {
    errors.description = `Description must be at most ${DESCRIPTION_LIMIT} characters.`;
  }

  return errors;
}
