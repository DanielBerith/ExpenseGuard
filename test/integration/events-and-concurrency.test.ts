import { eq } from "drizzle-orm";
import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { ConflictError } from "../../src/application/common/errors.js";
import type { ClaimApproved, ClaimRejected, ClaimSubmitted } from "../../src/domain/claims/expense-claim.js";
import { ChangeTracker } from "../../src/infrastructure/persistence/change-tracker.js";
import { createRepositories } from "../../src/infrastructure/persistence/repositories.js";
import { claims } from "../../src/infrastructure/persistence/schema.js";
import { ok, problem } from "./support/client.js";
import { startApp, type TestApp } from "./support/harness.js";

describe("domain events", () => {
  let t: TestApp;

  beforeEach(async () => {
    t = await startApp({ actor: "approver9" });
  });

  afterEach(() => t.close());

  it("publishes ClaimSubmitted on submission", async () => {
    const submitted = await t.api.submittedClaim(33);
    const events = t.events.received<ClaimSubmitted>("ClaimSubmitted");
    expect(events).toEqual([
      { type: "ClaimSubmitted", claimId: submitted.id, employeeId: submitted.employeeId, total: 33, occurredAt: t.clock.now() },
    ]);
  });

  it("publishes ClaimApproved with the approver", async () => {
    const approved = await t.api.approvedClaim();
    const events = t.events.received<ClaimApproved>("ClaimApproved");
    expect(events.map((e) => [e.claimId, e.approvedBy, e.total])).toEqual([[approved.id, "approver9", 20]]);
  });

  it("publishes ClaimRejected with the reason", async () => {
    const submitted = await t.api.submittedClaim();
    await t.api.reject(submitted.id, "Missing project code");
    const events = t.events.received<ClaimRejected>("ClaimRejected");
    expect(events.map((e) => [e.claimId, e.rejectedBy, e.reason])).toEqual([[submitted.id, "approver9", "Missing project code"]]);
  });

  it("publishes nothing when a submission fails", async () => {
    const employee = await t.api.createEmployee();
    const claim = await t.api.createClaim(employee.id);
    problem(await t.api.submit(claim.id), 422);
    expect(t.events.events).toEqual([]);
  });

  it("publishes nothing on payment", async () => {
    const approved = await t.api.approvedClaim();
    t.events.clear();
    ok(await t.api.pay(approved.id));
    expect(t.events.events).toEqual([]);
  });
});

describe("concurrency", () => {
  let t: TestApp;

  beforeEach(async () => {
    t = await startApp();
  });

  afterEach(() => t.close());

  function versionOf(claimId: number): number | undefined {
    return t.database.db.select({ version: claims.version }).from(claims).where(eq(claims.id, claimId)).get()?.version;
  }

  /** Two independent loads of the same data, as two requests would make without the write lock. */
  function session(actor: string) {
    const tracker = new ChangeTracker(t.database.db, actor, t.clock.now());
    return { tracker, repositories: createRepositories({ db: t.database.db, tracker, now: t.clock.now() }) };
  }

  it("increases the version with every update", async () => {
    const draft = await t.api.draftClaim();
    const before = versionOf(draft.claim.id) ?? 0;
    ok(await t.api.submit(draft.claim.id));
    expect(versionOf(draft.claim.id)).toBe(before + 1);
  });

  it("refuses to save a stale claim", async () => {
    const submitted = await t.api.submittedClaim();
    const first = session("approver1");
    const second = session("approver2");
    const firstCopy = first.repositories.claims.get(submitted.id);
    const secondCopy = second.repositories.claims.get(submitted.id);

    firstCopy?.approve("approver1", null, t.clock.now());
    first.tracker.flush();
    secondCopy?.reject("approver2", "Too expensive", t.clock.now());

    expect(() => second.tracker.flush()).toThrow(ConflictError);
    expect(() => second.tracker.flush()).toThrow(`ExpenseClaim ${submitted.id} was changed by someone else; reload it and try again.`);
    expect((await t.api.getClaim(submitted.id)).status).toBe("Approved");
  });

  it("serialises competing decisions so the second sees the first", async () => {
    const submitted = await t.api.submittedClaim();
    const [approve, reject] = await Promise.all([t.api.approve(submitted.id), t.api.reject(submitted.id, "Too expensive")]);
    expect(approve.status).toBe(200);
    expect(problem(reject, 409).detail).toBe("Expense claim cannot move from Approved to Rejected.");
  });
});
