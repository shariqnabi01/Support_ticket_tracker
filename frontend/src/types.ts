export type TicketStatus = "open" | "in_progress" | "closed";
export type TicketPriority = "low" | "medium" | "high";

export interface Ticket {
  id: number;
  title: string;
  description: string | null;
  status: TicketStatus;
  priority: TicketPriority;
  createdAt: string;
  updatedAt: string;
}

export interface PagedTickets {
  items: Ticket[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
}

export interface TicketSummary {
  byStatus: {
    open: number;
    in_progress: number;
    closed: number;
  };
  byPriority: {
    low: number;
    medium: number;
    high: number;
  };
}

export interface TicketDraft {
  title: string;
  description: string;
  priority: TicketPriority;
}

export interface TicketWrite {
  title: string;
  description: string;
  status: TicketStatus;
  priority: TicketPriority;
}
