import { count, eq } from "drizzle-orm";
import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { expenseLines } from "../../src/infrastructure/persistence/schema.js";
import { fieldErrors, ok, problem } from "./support/client.js";
import { startApp, Yesterday, type TestApp } from "./support/harness.js";

describe("claim lifecycle", () => {
  let t: TestApp;

  beforeEach(async () => {
    t = await startApp({ actor: "approver1" });
  });

  afterEach(() => t.close());

  it("goes from draft to paid", async () => {
    const draft = await t.api.draftClaim(42.5, Yesterday, "Site visit");
    expect(draft.claim.status).toBe("Draft");
    expect(draft.claim.allowedTransitions).toEqual(["Submitted"]);

    const submitted = ok(await t.api.submit(draft.claim.id));
    const approved = ok(await t.api.approve(draft.claim.id, "Fine"));
    const paid = ok(await t.api.pay(draft.claim.id, "PAY-0042"));

    expect(submitted.status).toBe("Submitted");
    expect(submitted.submittedAt).toBe(t.clock.now().toISOString());
    expect(submitted.allowedTransitions).toEqual(["Approved", "Rejected"]);
    expect(approved.status).toBe("Approved");
    expect(approved.decisions).toEqual([expect.objectContaining({ decidedBy: "approver1", comment: "Fine", outcome: "Approved", level: 1 })]);
    expect(paid.status).toBe("Paid");
    expect(paid.paymentReference).toBe("PAY-0042");
    expect(paid.paidAt).not.toBeNull();
    expect(paid.allowedTransitions).toEqual([]);
    expect(paid.total).toBe(42.5);
    expect(paid.employeeNumber).toBe(draft.employee.employeeNumber);
  });

  it("keeps the reason of a rejected claim, which cannot be paid", async () => {
    const submitted = await t.api.submittedClaim();
    const rejected = ok(await t.api.reject(submitted.id, "Duplicate of an earlier claim"));
    const pay = problem(await t.api.pay(submitted.id), 409);

    expect(rejected.status).toBe("Rejected");
    expect(rejected.decisions.map((d: any) => d.comment)).toEqual(["Duplicate of an earlier claim"]);
    expect(pay.code).toBe("invalid_status_transition");
  });

  it("needs a reason to reject", async () => {
    const submitted = await t.api.submittedClaim();
    const body = problem(await t.api.reject(submitted.id, " "), 400);
    expect(fieldErrors(body, "reason")).toEqual(["Required."]);
    expect((await t.api.getClaim(submitted.id)).status).toBe("Submitted");
  });

  it("approves and pays without a request body", async () => {
    const submitted = await t.api.submittedClaim();
    ok(await t.client.post(`/api/claims/${submitted.id}/approve`));
    const paid = ok(await t.client.post(`/api/claims/${submitted.id}/pay`));
    expect(paid.status).toBe("Paid");
    expect(paid.paymentReference).toBeNull();
    expect(paid.decisions.map((d: any) => d.comment)).toEqual([null]);
  });

  it("refuses to approve a draft", async () => {
    const draft = await t.api.draftClaim();
    const body = problem(await t.api.approve(draft.claim.id), 409);
    expect(body.detail).toBe("Expense claim cannot move from Draft to Approved.");
    expect(body.code).toBe("invalid_status_transition");
  });

  it("refuses to pay a submitted claim", async () => {
    const submitted = await t.api.submittedClaim();
    problem(await t.api.pay(submitted.id), 409);
  });

  it("refuses to submit twice", async () => {
    const submitted = await t.api.submittedClaim();
    expect(problem(await t.api.submit(submitted.id), 409).detail).toBe("Expense claim cannot move from Submitted to Submitted.");
  });

  it("refuses to reject an approved claim", async () => {
    const approved = await t.api.approvedClaim();
    problem(await t.api.reject(approved.id, "Too late"), 409);
  });

  it("does not let a submitted claim be edited", async () => {
    const submitted = await t.api.submittedClaim();
    const line = submitted.lines[0];
    const retitle = problem(await t.client.put(`/api/claims/${submitted.id}`, { title: "New title" }), 422);
    const addLine = problem(await t.api.postLine(submitted.id, t.api.lineBody(line.categoryId, { amount: 5 })), 422);
    const removeLine = problem(await t.client.delete(`/api/claims/${submitted.id}/lines/${line.id}`), 422);
    for (const body of [retitle, addLine, removeLine]) {
      expect(body.code).toBe("claim_not_editable");
    }
    expect(retitle.detail).toBe(`Claim ${submitted.id} is Submitted and can no longer be changed.`);
  });

  it("retitles a draft", async () => {
    const draft = await t.api.draftClaim();
    const updated = ok(await t.client.put(`/api/claims/${draft.claim.id}`, { title: "  Conference  " }));
    expect(updated.title).toBe("Conference");
  });

  it("deletes a draft with its lines", async () => {
    const draft = await t.api.draftClaim();
    const res = await t.client.delete(`/api/claims/${draft.claim.id}`);
    expect(res.status).toBe(204);
    problem(await t.client.get(`/api/claims/${draft.claim.id}`), 404);
    const remaining = t.database.db.select({ value: count() }).from(expenseLines).where(eq(expenseLines.claimId, draft.claim.id)).get();
    expect(remaining?.value).toBe(0);
  });

  it("does not delete a submitted claim", async () => {
    const submitted = await t.api.submittedClaim();
    const body = problem(await t.client.delete(`/api/claims/${submitted.id}`), 422);
    expect(body.code).toBe("claim_not_deletable");
  });

  it("does not let an inactive employee raise a claim", async () => {
    const employee = await t.api.createEmployee();
    await t.client.post(`/api/employees/${employee.id}/deactivate`);
    const body = problem(await t.client.post("/api/claims", { employeeId: employee.id, title: "Trip" }), 422);
    expect(body.code).toBe("employee_inactive");
  });

  it("returns 404 for a claim for an unknown employee", async () => {
    const body = problem(await t.client.post("/api/claims", { employeeId: 987654, title: "Trip" }), 404);
    expect(body.detail).toBe("Employee 987654 was not found.");
  });

  it("needs an employee and a title", async () => {
    const body = problem(await t.client.post("/api/claims", { employeeId: null, title: null }), 400);
    expect(fieldErrors(body, "employeeId")).toEqual(["Required."]);
    expect(fieldErrors(body, "title")).toEqual(["Required."]);
  });

  it("takes decision times from the clock", async () => {
    const submitted = await t.api.submittedClaim();
    await t.clock.advance(3 * 60 * 60 * 1000);
    const approved = ok(await t.api.approve(submitted.id));
    const now = t.clock.now().toISOString();
    expect(approved.decidedAt).toBe(now);
    expect(approved.decisions[0].decidedAt).toBe(now);
    expect(approved.decidedAt > approved.submittedAt).toBe(true);
  });
});
