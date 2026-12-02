import { afterEach, beforeEach, describe, expect, it } from "vitest";
import type { ClaimStatus } from "../../src/domain/claims/expense-claim.js";
import type { DateOnly } from "../../src/domain/common/dates.js";
import { fieldErrors, ok, problem } from "./support/client.js";
import { startApp, Today, type TestApp } from "./support/harness.js";

const marchSecond: DateOnly = "2026-03-02";
const februaryTwentieth: DateOnly = "2026-02-20";

type Line = [categoryId: number, amount: number, date: DateOnly];

describe("monthly totals report", () => {
  let t: TestApp;

  beforeEach(async () => {
    t = await startApp();
  });

  afterEach(() => t.close());

  function report(query: string): Promise<any> {
    return t.client.getOk(`/api/reports/monthly-totals?${query}`);
  }

  async function claimIn(status: ClaimStatus, employeeId: number, ...lines: Line[]): Promise<number> {
    const { id } = await t.api.createClaim(employeeId);
    for (const [categoryId, amount, date] of lines) {
      await t.api.addLine(id, categoryId, { amount, date });
    }
    if (status === "Draft") {
      return id;
    }
    ok(await t.api.submit(id));
    if (status === "Rejected") {
      ok(await t.api.reject(id, "Not allowed"));
    } else if (status === "Approved" || status === "Paid") {
      ok(await t.api.approve(id));
      if (status === "Paid") {
        ok(await t.api.pay(id));
      }
    }
    return id;
  }

  it("totals approved and paid claims per employee and category", async () => {
    const employee = await t.api.createEmployee();
    const meals = await t.api.createCategory();
    const travel = await t.api.createCategory();
    await claimIn("Approved", employee.id, [meals.id, 10, marchSecond], [travel.id, 25, marchSecond]);
    await claimIn("Paid", employee.id, [meals.id, 15.5, "2026-03-05"]);
    await claimIn("Submitted", employee.id, [meals.id, 100, marchSecond]);
    await claimIn("Rejected", employee.id, [meals.id, 200, marchSecond]);
    await claimIn("Draft", employee.id, [meals.id, 300, marchSecond]);

    const result = await report(`year=2026&month=3&employeeId=${employee.id}`);

    expect([result.year, result.month]).toEqual([2026, 3]);
    expect(result.statusesIncluded).toEqual(["Approved", "Paid"]);
    expect(result.rows.totalCount).toBe(2);
    const mealsRow = result.rows.items.find((r: any) => r.categoryId === meals.id);
    expect([mealsRow.lineCount, mealsRow.total]).toEqual([2, 25.5]);
    expect(result.rows.items.find((r: any) => r.categoryId === travel.id).total).toBe(25);
    expect(result.grandTotal).toBe(50.5);
    expect(result.lineCount).toBe(3);
    expect(result.employeeTotals).toEqual([
      { employeeId: employee.id, employeeNumber: employee.employeeNumber, employeeName: employee.displayName, lineCount: 3, total: 50.5 },
    ]);
  });

  it("can include submitted claims", async () => {
    const employee = await t.api.createEmployee();
    const category = await t.api.createCategory();
    await claimIn("Approved", employee.id, [category.id, 10, marchSecond]);
    await claimIn("Submitted", employee.id, [category.id, 5, marchSecond]);
    const result = await report(`year=2026&month=3&employeeId=${employee.id}&includeSubmitted=true`);
    expect(result.grandTotal).toBe(15);
    expect(result.statusesIncluded).toEqual(["Submitted", "Approved", "Paid"]);
  });

  it("reports a line in the month of its expense date", async () => {
    const employee = await t.api.createEmployee();
    const category = await t.api.createCategory();
    await claimIn("Approved", employee.id, [category.id, 10, februaryTwentieth], [category.id, 7, marchSecond]);
    expect((await report(`year=2026&month=2&employeeId=${employee.id}`)).grandTotal).toBe(10);
    expect((await report(`year=2026&month=3&employeeId=${employee.id}`)).grandTotal).toBe(7);
  });

  it("can be limited to one category", async () => {
    const employee = await t.api.createEmployee();
    const meals = await t.api.createCategory();
    const travel = await t.api.createCategory();
    await claimIn("Approved", employee.id, [meals.id, 10, marchSecond], [travel.id, 99, marchSecond]);
    const result = await report(`year=2026&month=3&employeeId=${employee.id}&categoryId=${travel.id}`);
    expect(result.grandTotal).toBe(99);
    expect(result.categoryTotals.map((c: any) => c.categoryId)).toEqual([travel.id]);
  });

  it("covers several employees with subtotals", async () => {
    const category = await t.api.createCategory();
    const first = await t.api.createEmployee();
    const second = await t.api.createEmployee();
    await claimIn("Approved", first.id, [category.id, 12, marchSecond]);
    await claimIn("Paid", second.id, [category.id, 8, marchSecond]);
    const result = await report(`year=2026&month=3&categoryId=${category.id}`);
    const byId = [...result.employeeTotals].sort((a: any, b: any) => a.employeeId - b.employeeId);
    expect(byId.map((e: any) => e.total)).toEqual([12, 8]);
    expect(result.categoryTotals.map((c: any) => c.total)).toEqual([20]);
  });

  it("defaults to the current month", async () => {
    const employee = await t.api.createEmployee();
    const category = await t.api.createCategory();
    await claimIn("Approved", employee.id, [category.id, 4, Today]);
    const result = await report(`employeeId=${employee.id}`);
    expect([result.year, result.month]).toEqual([2026, 3]);
    expect(result.grandTotal).toBe(4);
  });

  it("uses the current month when only a year is given", async () => {
    const employee = await t.api.createEmployee();
    const category = await t.api.createCategory();
    await claimIn("Approved", employee.id, [category.id, 6, Today]);
    const result = await report(`year=2026&employeeId=${employee.id}`);
    expect([result.year, result.month, result.grandTotal]).toEqual([2026, 3, 6]);
  });

  it("pages the rows but totals everything", async () => {
    const employee = await t.api.createEmployee();
    const lines: Line[] = [];
    for (let i = 0; i < 3; i++) {
      lines.push([(await t.api.createCategory()).id, 10, marchSecond]);
    }
    await claimIn("Approved", employee.id, ...lines);
    const result = await report(`year=2026&month=3&employeeId=${employee.id}&pageSize=2&page=2`);
    expect(result.rows.items).toHaveLength(1);
    expect(result.rows.totalCount).toBe(3);
    expect(result.grandTotal).toBe(30);
  });

  it("refuses an invalid month", async () => {
    const body = problem(await t.client.get("/api/reports/monthly-totals?year=2026&month=13"), 400);
    expect(fieldErrors(body, "month")).toEqual(["Must be between 1 and 12."]);
  });

  it("needs a year when a month is given", async () => {
    const body = problem(await t.client.get("/api/reports/monthly-totals?month=2"), 400);
    expect(fieldErrors(body, "year")).toEqual(["Required when month is given."]);
  });
});
