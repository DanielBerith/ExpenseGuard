import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { seedSampleData } from "../../src/infrastructure/seeding/sample-data.js";
import { ok } from "./support/client.js";
import { startApp, type TestApp } from "./support/harness.js";

describe("sample data", () => {
  let t: TestApp;

  beforeEach(async () => {
    t = await startApp({ seed: true });
  });

  afterEach(() => t.close());

  async function claims(): Promise<any[]> {
    return (await t.client.getOk("/api/claims?pageSize=100")).items;
  }

  async function claimTitled(title: string): Promise<any> {
    const summary = (await claims()).find((c) => c.title === title);
    expect(summary, title).toBeDefined();
    return t.api.getClaim(summary.id);
  }

  it("has a claim in every status", async () => {
    const statuses = new Set((await claims()).map((c) => c.status));
    expect([...statuses].sort()).toEqual(["Approved", "Draft", "Paid", "Rejected", "Submitted"]);
  });

  it("has a draft that passes policy", async () => {
    const draft = await claimTitled("Client meeting");
    const check = await t.client.getOk(`/api/claims/${draft.id}/policy-check`);
    expect(check.passed).toBe(true);
  });

  it("has a draft breaking each line rule", async () => {
    const draft = await claimTitled("Conference week");
    const check = await t.client.getOk(`/api/claims/${draft.id}/policy-check`);
    const codes = check.violations.map((v: any) => v.code);
    expect(codes).toEqual(expect.arrayContaining(["max_per_line_exceeded", "receipt_missing", "future_date", "daily_limit_exceeded"]));
  });

  it("has a draft breaking the daily limit with another claim and using an inactive category", async () => {
    const draft = await claimTitled("Second night");
    const check = await t.client.getOk(`/api/claims/${draft.id}/policy-check`);
    const daily = check.violations.find((v: any) => v.code === "daily_limit_exceeded");
    expect(daily.message).toContain("including 180.00 on other claims");
    expect(check.violations.map((v: any) => v.code)).toContain("category_inactive");
  });

  it("has an inactive employee, an inactive category and a mileage category", async () => {
    const employees = await t.client.getOk("/api/employees?isActive=false");
    expect(employees.items.map((e: any) => e.employeeNumber)).toEqual(["E004"]);
    const inactive = await t.client.getOk("/api/categories?isActive=false");
    expect(inactive.items.map((c: any) => c.code)).toEqual(["GIFTS"]);
    const mileage = await t.client.getOk("/api/categories?kind=Mileage");
    expect(mileage.items[0].policy.mileageRatePerKm).toBe(0.45);
  });

  it("uses placeholder contact details only", async () => {
    const employees = await t.client.getOk("/api/employees");
    for (const employee of employees.items) {
      expect(employee.email).toMatch(/^user\d+@example\.com$/);
      expect(employee.displayName).toMatch(/^Employee \d{3}$/);
    }
  });

  it("shows the previous month in the monthly report", async () => {
    const report = await t.client.getOk("/api/reports/monthly-totals?year=2026&month=2");
    expect(report.grandTotal).toBe(180 + 45 + 54 + 180 + 64.5 + 12);
    expect(report.employeeTotals.map((e: any) => e.employeeNumber)).toEqual(["E001", "E002"]);
  });

  it("does not add the data twice", async () => {
    const before = (await t.client.getOk("/api/employees")).totalCount;
    expect(await seedSampleData(t.app.services, t.clock)).toBe(false);
    expect((await t.client.getOk("/api/employees")).totalCount).toBe(before);
  });

  it("has a paid claim with a payment reference and an approval", async () => {
    const paid = await claimTitled("Site visit to Sample Property 1");
    expect(paid.status).toBe("Paid");
    expect(paid.paymentReference).toBe("PAY-0001");
    expect(paid.decisions).toEqual([expect.objectContaining({ outcome: "Approved", comment: "Within policy.", decidedBy: "system" })]);
    expect(paid.lines.find((l: any) => l.distanceKm === 120).amount).toBe(54);
  });

  it("has a rejected claim with its reason", async () => {
    const rejected = await claimTitled("Team lunch");
    expect(rejected.decisions[0].comment).toBe("Supplier meals are paid by the supplier budget.");
    const res = await t.client.get(`/api/claims/${rejected.id}`);
    expect(ok(res).allowedTransitions).toEqual([]);
  });
});
