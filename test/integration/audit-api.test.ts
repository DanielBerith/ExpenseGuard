import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { dateOf } from "../../src/domain/common/dates.js";
import { created, fieldErrors, ok, problem, TestClient, uniqueCode } from "./support/client.js";
import { startApp, type TestApp } from "./support/harness.js";

describe("audit api", () => {
  let t: TestApp;

  beforeEach(async () => {
    t = await startApp({ actor: "auditor1" });
  });

  afterEach(() => t.close());

  function audit(query: string): Promise<any> {
    return t.client.getOk(`/api/audit?${query}`);
  }

  it("writes a created entry with the actor and time", async () => {
    const employee = await t.api.createEmployee();
    const page = await audit(`entityType=Employee&entityId=${employee.id}`);
    expect(page.items).toHaveLength(1);
    const entry = page.items[0];
    expect(entry.action).toBe("Created");
    expect(entry.summary).toBe("Employee created");
    expect(entry.actor).toBe("auditor1");
    expect(entry.occurredAt).toBe(t.clock.now().toISOString());
    expect(entry.changes.employeeNumber).toBe(employee.employeeNumber);
  });

  it("audits every status change of a claim", async () => {
    const submitted = await t.api.submittedClaim();
    ok(await t.api.approve(submitted.id));
    ok(await t.api.pay(submitted.id, "PAY-0007"));

    const entries = await audit(`entityType=ExpenseClaim&entityId=${submitted.id}&action=Updated`);

    expect(entries.items.filter((e: any) => e.summary.startsWith("Status")).map((e: any) => e.summary)).toEqual([
      "Status changed from Approved to Paid",
      "Status changed from Submitted to Approved",
      "Status changed from Draft to Submitted",
    ]);
    const paid = entries.items[0];
    expect(paid.changes.status).toEqual({ from: "Approved", to: "Paid" });
    expect(paid.changes.paymentReference).toEqual({ from: null, to: "PAY-0007" });
  });

  it("audits an approval decision as a new record", async () => {
    const submitted = await t.api.submittedClaim();
    ok(await t.api.approve(submitted.id, "ok"));
    const decisions = await audit("entityType=ClaimDecision&action=Created&actor=auditor1");
    expect(decisions.items.map((d: any) => d.changes.claimId)).toContain(submitted.id);
  });

  it("writes a deleted entry when a line is removed", async () => {
    const draft = await t.api.draftClaim();
    const lineId = draft.claim.lines[0].id;
    await t.client.delete(`/api/claims/${draft.claim.id}/lines/${lineId}`);
    const page = await audit(`entityType=ExpenseLine&entityId=${lineId}&action=Deleted`);
    expect(page.items.map((e: any) => [e.summary, e.changes.claimId])).toEqual([["ExpenseLine deleted", draft.claim.id]]);
  });

  it("records the real claim id on a new line", async () => {
    const draft = await t.api.draftClaim();
    const page = await audit(`entityType=ExpenseLine&entityId=${draft.claim.lines[0].id}`);
    expect(page.items.map((e: any) => e.changes.claimId)).toEqual([draft.claim.id]);
  });

  it("records requests without an actor header as anonymous", async () => {
    const anonymous = new TestClient(t.app.server, "");
    const number = uniqueCode("E");
    const employee = created(
      await anonymous.post("/api/employees", { employeeNumber: number, displayName: "Employee", email: `${number}@example.com`, department: "Department A" }),
    );
    const page = await audit(`entityType=Employee&entityId=${employee.id}`);
    expect(page.items[0].actor).toBe("anonymous");
  });

  it("leaves no entries for rejected requests", async () => {
    const before = (await audit("pageSize=1")).totalCount;
    problem(await t.client.post("/api/employees", { employeeNumber: null, displayName: null, email: null, department: null }), 400);
    problem(await t.client.post("/api/claims/999999/submit"), 404);
    const draft = await t.api.draftClaim();
    const afterDraft = (await audit("pageSize=1")).totalCount;
    problem(await t.client.post(`/api/claims/${draft.claim.id}/approve`), 409);
    expect(afterDraft).toBeGreaterThan(before);
    expect((await audit("pageSize=1")).totalCount).toBe(afterDraft);
  });

  it("summarises a deactivation", async () => {
    const employee = await t.api.createEmployee();
    await t.client.post(`/api/employees/${employee.id}/deactivate`);
    const entries = await audit(`entityType=Employee&entityId=${employee.id}&action=Updated`);
    expect(entries.items.map((e: any) => e.summary)).toEqual(["Employee deactivated"]);
  });

  it("filters by date and pages newest first", async () => {
    await t.api.createEmployee();
    await t.clock.advance(30 * 24 * 60 * 60 * 1000);
    const day = dateOf(t.clock.now());
    const first = await t.api.createEmployee();
    await t.clock.advance(5 * 60 * 1000);
    const second = await t.api.createEmployee();

    const page = await audit(`from=${day}&to=${day}&entityType=employee&pageSize=1`);

    expect(page.totalCount).toBe(2);
    expect(page.items.map((e: any) => e.entityId)).toEqual([String(second.id)]);
    expect(first.id).not.toBe(second.id);
  });

  it("validates the query", async () => {
    const range = problem(await t.client.get("/api/audit?from=2026-03-02&to=2026-03-01"), 400);
    expect(fieldErrors(range, "to")).toEqual(["Must be on or after from."]);
    const action = problem(await t.client.get("/api/audit?action=Moved&page=0"), 400);
    expect(fieldErrors(action, "action")).toEqual(["Must be one of: Created, Updated, Deleted."]);
    expect(fieldErrors(action, "page")).toEqual(["Must be between 1 and 100000."]);
  });
});
