import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { created, fieldErrors, ok, problem, uniqueCode, type ApiResponse } from "./support/client.js";
import { startApp, Yesterday, type TestApp } from "./support/harness.js";

describe("categories api", () => {
  let t: TestApp;

  beforeEach(async () => {
    t = await startApp();
  });

  afterEach(() => t.close());

  function postCategory(
    kind: string,
    maxPerLine: number | null,
    dailyLimit: number | null,
    receiptRequiredAbove: number | null,
    mileageRatePerKm: number | null,
    code = uniqueCode("C"),
  ): Promise<ApiResponse> {
    return t.client.post("/api/categories", { code, name: "Category", kind, maxPerLine, dailyLimit, receiptRequiredAbove, mileageRatePerKm });
  }

  it("creates a standard category and returns its policy", async () => {
    const res = await postCategory("Standard", 60, 100, 25, null, "meals-x1");
    const category = created(res);
    expect(category.code).toBe("MEALS-X1");
    expect(category.policy).toEqual({ maxPerLine: 60, dailyLimit: 100, receiptRequiredAbove: 25, mileageRatePerKm: null });
    expect(category.isActive).toBe(true);
    expect(res.location).toBe(`/api/categories/${category.id}`);
  });

  it("keeps the rate of a mileage category", async () => {
    const category = await t.api.createCategory({ kind: "Mileage", mileageRatePerKm: 0.4512 });
    expect(category.kind).toBe("Mileage");
    expect(category.policy.mileageRatePerKm).toBe(0.4512);
  });

  it("refuses a mileage category without a rate", async () => {
    expect(problem(await postCategory("Mileage", null, null, null, null), 422).code).toBe("invalid_policy");
  });

  it("refuses a standard category with a mileage rate", async () => {
    expect(problem(await postCategory("Standard", null, null, null, 0.45), 422).detail).toBe("Only mileage categories can have a mileage rate.");
  });

  it("refuses a maximum per line above the daily limit", async () => {
    const body = problem(await postCategory("Standard", 200, 100, null, null), 422);
    expect(body.detail).toBe("The maximum per line cannot be higher than the daily limit.");
  });

  it("returns field errors for invalid values", async () => {
    const res = await t.client.post("/api/categories", {
      code: "X",
      name: null,
      kind: null,
      maxPerLine: -1,
      dailyLimit: 10.123,
      receiptRequiredAbove: -5,
      mileageRatePerKm: null,
    });
    const body = problem(res, 400);
    expect(fieldErrors(body, "code")).toEqual(["Must be 2 or more letters, digits, dashes or underscores."]);
    expect(fieldErrors(body, "name")).toEqual(["Required."]);
    expect(fieldErrors(body, "kind")).toEqual(["Required."]);
    expect(fieldErrors(body, "maxPerLine")).toEqual(["Must be greater than 0."]);
    expect(fieldErrors(body, "dailyLimit")).toEqual(["Can have at most 2 decimals."]);
    expect(fieldErrors(body, "receiptRequiredAbove")).toEqual(["Must be at least 0."]);
  });

  it("rejects an unknown kind", async () => {
    const body = problem(await postCategory("Travel", null, null, null, null), 400);
    expect(fieldErrors(body, "kind")).toEqual(["Must be one of: Standard, Mileage."]);
  });

  it("treats a duplicate code as a conflict whatever its case", async () => {
    const code = uniqueCode("C");
    created(await postCategory("Standard", null, null, null, null, code));
    const body = problem(await postCategory("Standard", null, null, null, null, code.toLowerCase()), 409);
    expect(body.detail).toBe(`Category code ${code} is already in use.`);
  });

  it("updates the name and the policy", async () => {
    const category = await t.api.createCategory({ maxPerLine: 60 });
    const updated = ok(
      await t.client.put(`/api/categories/${category.id}`, {
        name: "Renamed",
        maxPerLine: 80,
        dailyLimit: 150,
        receiptRequiredAbove: 10,
        mileageRatePerKm: null,
      }),
    );
    expect(updated.name).toBe("Renamed");
    expect(updated.policy).toEqual({ maxPerLine: 80, dailyLimit: 150, receiptRequiredAbove: 10, mileageRatePerKm: null });
  });

  it("does not let an update remove the mileage rate", async () => {
    const category = await t.api.createCategory({ kind: "Mileage", mileageRatePerKm: 0.45 });
    const res = await t.client.put(`/api/categories/${category.id}`, { name: "Mileage" });
    problem(res, 422);
    expect((await t.client.getOk(`/api/categories/${category.id}`)).policy.mileageRatePerKm).toBe(0.45);
  });

  it("does not allow a deactivated category on new lines", async () => {
    const draft = await t.api.draftClaim();
    ok(await t.client.post(`/api/categories/${draft.category.id}/deactivate`));
    const res = await t.api.postLine(draft.claim.id, t.api.lineBody(draft.category.id, { amount: 5, date: Yesterday }));
    expect(problem(res, 422).code).toBe("category_inactive");
  });

  it("allows a reactivated category again", async () => {
    const draft = await t.api.draftClaim();
    await t.client.post(`/api/categories/${draft.category.id}/deactivate`);
    await t.client.post(`/api/categories/${draft.category.id}/activate`);
    const line = await t.api.addLine(draft.claim.id, draft.category.id, { amount: 5 });
    expect(line.amount).toBe(5);
  });

  it("filters by kind, active flag and search", async () => {
    const standard = await t.api.createCategory({ name: "Filter standard" });
    const mileage = await t.api.createCategory({ kind: "Mileage", mileageRatePerKm: 0.3, name: "Filter mileage" });
    const inactive = await t.api.createCategory({ name: "Filter inactive" });
    await t.api.createCategory({ name: "Something else" });
    await t.client.post(`/api/categories/${inactive.id}/deactivate`);

    const all = await t.client.getOk("/api/categories?search=filter");
    const mileageOnly = await t.client.getOk("/api/categories?search=filter&kind=mileage");
    const activeOnly = await t.client.getOk("/api/categories?search=filter&isActive=true");

    expect(all.totalCount).toBe(3);
    expect(mileageOnly.items.map((c: any) => c.id)).toEqual([mileage.id]);
    expect(activeOnly.items.map((c: any) => c.id).sort()).toEqual([standard.id, mileage.id].sort());
  });

  it("returns 404 for an unknown category", async () => {
    problem(await t.client.get("/api/categories/424242"), 404);
  });
});
