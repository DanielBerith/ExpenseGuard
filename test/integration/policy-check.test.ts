import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { addDays } from "../../src/domain/common/dates.js";
import { ok, problem } from "./support/client.js";
import { startApp, Today, Yesterday, type TestApp } from "./support/harness.js";

const day = 24 * 60 * 60 * 1000;

function codesOf(body: any): string[] {
  return body.violations.map((v: any) => v.code);
}

describe("policy check", () => {
  let t: TestApp;

  beforeEach(async () => {
    t = await startApp();
  });

  afterEach(() => t.close());

  function check(claimId: number): Promise<any> {
    return t.client.getOk(`/api/claims/${claimId}/policy-check`);
  }

  it("returns every violation when a claim breaking policy is submitted", async () => {
    const employee = await t.api.createEmployee();
    const meals = await t.api.createCategory({ maxPerLine: 60, dailyLimit: 100, receiptRequiredAbove: 25, name: "Meals" });
    const claim = await t.api.createClaim(employee.id);
    const tooHigh = await t.api.addLine(claim.id, meals.id, { amount: 75, receipt: true });
    const noReceipt = await t.api.addLine(claim.id, meals.id, { amount: 40, receipt: false });

    const body = problem(await t.api.submit(claim.id), 422);

    expect(body.code).toBe("policy_violation");
    expect(body.title).toBe("The claim breaks expense policy.");
    expect(body.detail).toBe("The claim breaks expense policy (3 violations).");
    expect(codesOf(body)).toEqual(["max_per_line_exceeded", "receipt_missing", "daily_limit_exceeded"]);
    expect(body.violations[0].message).toBe(`Line ${tooHigh.id}: 75.00 is more than the Meals maximum of 60.00 per line.`);
    expect(body.violations[1].message).toBe(`Line ${noReceipt.id}: a receipt is required for Meals amounts above 25.00.`);
    const daily = body.violations[2];
    expect(daily.lineIds).toEqual([tooHigh.id, noReceipt.id]);
    expect([daily.amount, daily.limit, daily.expenseDate, daily.categoryId]).toEqual([115, 100, Yesterday, meals.id]);
    expect(daily.message).toBe(`Meals on ${Yesterday}: 115.00 is more than the daily limit of 100.00.`);
    expect((await t.api.getClaim(claim.id)).status).toBe("Draft");
  });

  it("reports without changing the claim", async () => {
    const employee = await t.api.createEmployee();
    const category = await t.api.createCategory({ maxPerLine: 10 });
    const claim = await t.api.createClaim(employee.id);
    await t.api.addLine(claim.id, category.id, { amount: 11 });
    const result = await check(claim.id);
    expect(result.passed).toBe(false);
    expect(codesOf(result)).toEqual(["max_per_line_exceeded"]);
    expect((await t.api.getClaim(claim.id)).status).toBe("Draft");
  });

  it("passes a clean claim", async () => {
    const draft = await t.api.draftClaim();
    expect(await check(draft.claim.id)).toEqual({ claimId: draft.claim.id, passed: true, violations: [] });
  });

  it("does not submit an empty claim", async () => {
    const employee = await t.api.createEmployee();
    const claim = await t.api.createClaim(employee.id);
    const body = problem(await t.api.submit(claim.id), 422);
    expect(codesOf(body)).toEqual(["empty_claim"]);
    expect(body.detail).toBe("The claim breaks expense policy (1 violation).");
  });

  it("submits once the lines are fixed", async () => {
    const employee = await t.api.createEmployee();
    const category = await t.api.createCategory({ receiptRequiredAbove: 20 });
    const claim = await t.api.createClaim(employee.id);
    const line = await t.api.addLine(claim.id, category.id, { amount: 30, receipt: false });
    problem(await t.api.submit(claim.id), 422);
    ok(await t.client.put(`/api/claims/${claim.id}/lines/${line.id}`, t.api.lineBody(category.id, { amount: 30, receipt: true })));
    expect(ok(await t.api.submit(claim.id)).status).toBe("Submitted");
  });

  it("passes a future-dated line once its date arrives", async () => {
    const draft = await t.api.draftClaim(20, addDays(Today, 1));
    const before = await check(draft.claim.id);
    await t.clock.advance(day);
    const after = await check(draft.claim.id);
    expect(codesOf(before)).toEqual(["future_date"]);
    expect(after.passed).toBe(true);
  });

  it("counts submitted, approved and paid claims towards the daily limit, but not rejected ones or drafts", async () => {
    const employee = await t.api.createEmployee();
    const lodging = await t.api.createCategory({ dailyLimit: 250 });
    const date = addDays(Yesterday, -7);
    const claimWithLodging = async (amount: number) => {
      const claim = await t.api.createClaim(employee.id);
      await t.api.addLine(claim.id, lodging.id, { amount, date });
      return claim.id as number;
    };
    const rejected = await claimWithLodging(200);
    ok(await t.api.submit(rejected));
    ok(await t.api.reject(rejected, "Wrong date"));
    const approved = await claimWithLodging(100);
    ok(await t.api.submit(approved));
    ok(await t.api.approve(approved));
    await claimWithLodging(200);
    const candidate = await claimWithLodging(160);

    const result = await check(candidate);

    expect(codesOf(result)).toEqual(["daily_limit_exceeded"]);
    expect(result.violations[0].amount).toBe(260);
    expect(result.violations[0].message).toContain("260.00 including 100.00 on other claims");
  });

  it("does not count other employees' spending", async () => {
    const lodging = await t.api.createCategory({ dailyLimit: 100 });
    const other = await t.api.createEmployee();
    const otherClaim = await t.api.createClaim(other.id);
    await t.api.addLine(otherClaim.id, lodging.id, { amount: 90 });
    ok(await t.api.submit(otherClaim.id));
    const employee = await t.api.createEmployee();
    const claim = await t.api.createClaim(employee.id);
    await t.api.addLine(claim.id, lodging.id, { amount: 90 });
    expect((await check(claim.id)).passed).toBe(true);
  });

  it("reports a category deactivated after the line was added", async () => {
    const draft = await t.api.draftClaim();
    await t.client.post(`/api/categories/${draft.category.id}/deactivate`);
    const body = problem(await t.api.submit(draft.claim.id), 422);
    expect(codesOf(body)).toEqual(["category_inactive"]);
  });

  it("reports an employee deactivated after the claim was raised", async () => {
    const draft = await t.api.draftClaim();
    await t.client.post(`/api/employees/${draft.employee.id}/deactivate`);
    const result = await check(draft.claim.id);
    expect(codesOf(result)).toEqual(["employee_inactive"]);
    expect(result.violations[0].lineIds).toEqual([]);
  });

  it("applies policy changes at submission time", async () => {
    const draft = await t.api.draftClaim(80);
    ok(await t.client.put(`/api/categories/${draft.category.id}`, { name: "Tightened", maxPerLine: 50 }));
    const body = problem(await t.api.submit(draft.claim.id), 422);
    expect(codesOf(body)).toEqual(["max_per_line_exceeded"]);
  });

  it("checks the transition before the policy", async () => {
    const employee = await t.api.createEmployee();
    const claim = await t.api.createClaim(employee.id);
    problem(await t.api.submit(claim.id), 422);
    const submitted = await t.api.submittedClaim();
    await t.client.post(`/api/categories/${submitted.lines[0].categoryId}/deactivate`);
    expect(problem(await t.api.submit(submitted.id), 409).code).toBe("invalid_status_transition");
  });
});
