import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { dateOf } from "../../src/domain/common/dates.js";
import { fieldErrors, problem } from "./support/client.js";
import { startApp, type TestApp } from "./support/harness.js";

const minute = 60 * 1000;
const day = 24 * 60 * minute;

describe("claim list api", () => {
  let t: TestApp;

  beforeEach(async () => {
    t = await startApp();
  });

  afterEach(() => t.close());

  function list(query: string): Promise<any> {
    return t.client.getOk(`/api/claims?${query}`);
  }

  async function claim(employeeId: number, categoryId: number, amount: number, title = "Test claim"): Promise<number> {
    const created = await t.api.createClaim(employeeId, title);
    await t.api.addLine(created.id, categoryId, { amount });
    return created.id;
  }

  it("filters by employee and status", async () => {
    const employee = await t.api.createEmployee();
    const category = await t.api.createCategory();
    const draft = await claim(employee.id, category.id, 10);
    const submitted = await claim(employee.id, category.id, 20);
    await t.api.submit(submitted);
    await claim((await t.api.createEmployee()).id, category.id, 30);

    const all = await list(`employeeId=${employee.id}`);
    const onlySubmitted = await list(`employeeId=${employee.id}&status=submitted`);

    expect(all.items.map((c: any) => c.id)).toEqual([submitted, draft]);
    expect(onlySubmitted.items).toHaveLength(1);
    expect(onlySubmitted.items[0]).toMatchObject({
      id: submitted,
      status: "Submitted",
      total: 20,
      lineCount: 1,
      employeeNumber: employee.employeeNumber,
      employeeName: employee.displayName,
    });
  });

  it("searches titles", async () => {
    const employee = await t.api.createEmployee();
    const category = await t.api.createCategory();
    const match = await claim(employee.id, category.id, 10, "Visit T1234 site");
    await claim(employee.id, category.id, 10, "Something else");
    const result = await list("search=t1234");
    expect(result.items.map((c: any) => c.id)).toEqual([match]);
  });

  it("filters by submission date", async () => {
    const employee = await t.api.createEmployee();
    const category = await t.api.createCategory();
    const early = await claim(employee.id, category.id, 10);
    const late = await claim(employee.id, category.id, 10);
    await claim(employee.id, category.id, 10);
    await t.api.submit(early);
    const earlyDay = dateOf(t.clock.now());
    await t.clock.advance(3 * day);
    await t.api.submit(late);
    const lateDay = dateOf(t.clock.now());

    const onEarlyDay = await list(`employeeId=${employee.id}&submittedFrom=${earlyDay}&submittedTo=${earlyDay}`);
    const fromLateDay = await list(`employeeId=${employee.id}&submittedFrom=${lateDay}`);
    const anySubmission = await list(`employeeId=${employee.id}&submittedTo=${lateDay}`);

    expect(onEarlyDay.items.map((c: any) => c.id)).toEqual([early]);
    expect(fromLateDay.items.map((c: any) => c.id)).toEqual([late]);
    expect(anySubmission.totalCount).toBe(2);
  });

  it("filters by a total range, both ends included", async () => {
    const employee = await t.api.createEmployee();
    const category = await t.api.createCategory();
    await claim(employee.id, category.id, 9.99);
    const low = await claim(employee.id, category.id, 10);
    const middle = await claim(employee.id, category.id, 50);
    await claim(employee.id, category.id, 100.01);
    const result = await list(`employeeId=${employee.id}&minTotal=10&maxTotal=100`);
    expect(result.items.map((c: any) => c.id)).toEqual([middle, low]);
  });

  it("returns the newest first and pages", async () => {
    const employee = await t.api.createEmployee();
    const category = await t.api.createCategory();
    const ids: number[] = [];
    for (let i = 0; i < 5; i++) {
      ids.push(await claim(employee.id, category.id, 1));
      await t.clock.advance(minute);
    }
    const page1 = await list(`employeeId=${employee.id}&pageSize=2&page=1`);
    const page3 = await list(`employeeId=${employee.id}&pageSize=2&page=3`);
    expect(page1.items.map((c: any) => c.id)).toEqual([ids[4], ids[3]]);
    expect(page3.items.map((c: any) => c.id)).toEqual([ids[0]]);
    expect([page1.totalCount, page1.totalPages, page1.hasNextPage, page1.hasPreviousPage]).toEqual([5, 3, true, false]);
    expect(page3.hasPreviousPage).toBe(true);
  });

  it("returns field errors for invalid filters", async () => {
    const body = problem(await t.client.get("/api/claims?submittedFrom=2026-03-10&submittedTo=2026-03-01&minTotal=5&maxTotal=1"), 400);
    expect(fieldErrors(body, "submittedTo")).toEqual(["Must be on or after submittedFrom."]);
    expect(fieldErrors(body, "maxTotal")).toEqual(["Must be at least minTotal."]);
  });

  it("treats an unknown status as a bad request", async () => {
    const body = problem(await t.client.get("/api/claims?status=Archived"), 400);
    expect(fieldErrors(body, "status")).toEqual(["Must be one of: Draft, Submitted, Approved, Rejected, Paid."]);
  });
});
