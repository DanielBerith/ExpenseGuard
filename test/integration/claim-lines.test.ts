import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { addDays } from "../../src/domain/common/dates.js";
import { created, fieldErrors, ok, problem } from "./support/client.js";
import { startApp, Yesterday, type TestApp } from "./support/harness.js";

describe("claim lines api", () => {
  let t: TestApp;

  beforeEach(async () => {
    t = await startApp();
  });

  afterEach(() => t.close());

  it("returns an added line and updates the total", async () => {
    const draft = await t.api.draftClaim(10);
    const res = await t.api.postLine(draft.claim.id, t.api.lineBody(draft.category.id, { description: "Lunch", amount: 12.35, receipt: false }));
    const line = created(res);
    expect(res.location).toBe(`/api/claims/${draft.claim.id}/lines/${line.id}`);
    expect(line.amount).toBe(12.35);
    expect(line.hasReceipt).toBe(false);
    expect(line.categoryCode).toBe(draft.category.code);
    expect((await t.api.getClaim(draft.claim.id)).total).toBe(22.35);
  });

  it("works out a mileage amount from the rate", async () => {
    const draft = await t.api.draftClaim(10);
    const mileage = await t.api.createCategory({ kind: "Mileage", mileageRatePerKm: 0.45 });
    const line = await t.api.addLine(draft.claim.id, mileage.id, { amount: null, distanceKm: 35.5, receipt: false });
    expect(line.amount).toBe(15.98);
    expect(line.distanceKm).toBe(35.5);
    expect(line.mileageRatePerKm).toBe(0.45);
    expect((await t.api.getClaim(draft.claim.id)).total).toBe(25.98);
  });

  it("refuses an amount on a mileage line", async () => {
    const draft = await t.api.draftClaim();
    const mileage = await t.api.createCategory({ kind: "Mileage", mileageRatePerKm: 0.45 });
    const res = await t.api.postLine(draft.claim.id, t.api.lineBody(mileage.id, { amount: 20, receipt: false }));
    const body = problem(res, 422);
    expect(body.code).toBe("mileage_amount_not_allowed");
    expect(body.detail).toBe("Mileage lines take a distance; the amount is calculated.");
  });

  it("refuses a distance on a standard line", async () => {
    const draft = await t.api.draftClaim();
    const res = await t.api.postLine(draft.claim.id, t.api.lineBody(draft.category.id, { amount: null, distanceKm: 12 }));
    expect(problem(res, 422).code).toBe("distance_not_allowed");
  });

  it("replaces the values of an updated line", async () => {
    const draft = await t.api.draftClaim(10);
    const lineId = draft.claim.lines[0].id;
    const date = addDays(Yesterday, -3);
    const line = ok(
      await t.client.put(`/api/claims/${draft.claim.id}/lines/${lineId}`, t.api.lineBody(draft.category.id, { date, description: "Taxi", amount: 31, receipt: false })),
    );
    expect([line.id, line.amount, line.description, line.expenseDate, line.hasReceipt]).toEqual([lineId, 31, "Taxi", date, false]);
    expect((await t.api.getClaim(draft.claim.id)).total).toBe(31);
  });

  it("updates the total when a line is removed", async () => {
    const draft = await t.api.draftClaim(10);
    const extra = await t.api.addLine(draft.claim.id, draft.category.id, { amount: 5 });
    expect((await t.client.delete(`/api/claims/${draft.claim.id}/lines/${extra.id}`)).status).toBe(204);
    const claim = await t.api.getClaim(draft.claim.id);
    expect(claim.lines).toHaveLength(1);
    expect(claim.total).toBe(10);
  });

  it("returns 404 for an unknown line on update and delete", async () => {
    const draft = await t.api.draftClaim();
    const update = problem(await t.client.put(`/api/claims/${draft.claim.id}/lines/999999`, t.api.lineBody(draft.category.id, { amount: 5 })), 404);
    expect(update.detail).toBe("Expense line 999999 was not found.");
    problem(await t.client.delete(`/api/claims/${draft.claim.id}/lines/999999`), 404);
  });

  it("does not find the line of another claim", async () => {
    const first = await t.api.draftClaim();
    const second = await t.api.draftClaim();
    problem(await t.client.delete(`/api/claims/${second.claim.id}/lines/${first.claim.lines[0].id}`), 404);
    expect((await t.api.getClaim(first.claim.id)).lines).toHaveLength(1);
  });

  it("returns 404 for an unknown category", async () => {
    const draft = await t.api.draftClaim();
    const body = problem(await t.api.postLine(draft.claim.id, t.api.lineBody(555555, { amount: 5 })), 404);
    expect(body.detail).toBe("Category 555555 was not found.");
  });

  it("returns 404 for a line on an unknown claim", async () => {
    const category = await t.api.createCategory();
    const body = problem(await t.api.postLine(777777, t.api.lineBody(category.id, { amount: 5 })), 404);
    expect(body.detail).toBe("Claim 777777 was not found.");
  });

  it("refuses both an amount and a distance", async () => {
    const draft = await t.api.draftClaim();
    const body = problem(await t.api.postLine(draft.claim.id, t.api.lineBody(draft.category.id, { amount: 5, distanceKm: 10 })), 400);
    expect(fieldErrors(body, "amount")).toEqual(["Give either an amount or a distance, not both."]);
  });

  it("lists every missing field", async () => {
    const draft = await t.api.draftClaim();
    const res = await t.api.postLine(draft.claim.id, {
      categoryId: null,
      expenseDate: null,
      description: " ",
      amount: null,
      distanceKm: null,
      hasReceipt: null,
    });
    const body = problem(res, 400);
    expect(fieldErrors(body, "categoryId")).toEqual(["Required."]);
    expect(fieldErrors(body, "expenseDate")).toEqual(["Required."]);
    expect(fieldErrors(body, "description")).toEqual(["Required."]);
    expect(fieldErrors(body, "amount")).toEqual(["Give an amount, or a distance for mileage."]);
  });

  it("returns lines in date order", async () => {
    const draft = await t.api.draftClaim(20, Yesterday);
    await t.api.addLine(draft.claim.id, draft.category.id, { amount: 1, date: addDays(Yesterday, -5) });
    await t.api.addLine(draft.claim.id, draft.category.id, { amount: 2, date: addDays(Yesterday, -2) });
    const dates = (await t.api.getClaim(draft.claim.id)).lines.map((l: any) => l.expenseDate);
    expect(dates).toEqual([addDays(Yesterday, -5), addDays(Yesterday, -2), Yesterday]);
  });
});
