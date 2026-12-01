import { describe, expect, it } from "vitest";
import { validateTicketDraft } from "./validation.ts";

describe("validateTicketDraft", () => {
  it("requires a title", () => {
    expect(validateTicketDraft({ title: "   ", description: "", priority: "medium" }).title).toBe(
      "Title is required.",
    );
  });

  it("rejects a title over 120 characters", () => {
    const errors = validateTicketDraft({
      title: "a".repeat(121),
      description: "",
      priority: "low",
    });
    expect(errors.title).toMatch(/120/);
  });

  it("accepts a normal ticket", () => {
    expect(
      validateTicketDraft({
        title: "Printer jam",
        description: "Tray 2",
        priority: "high",
      }),
    ).toEqual({});
  });
});
