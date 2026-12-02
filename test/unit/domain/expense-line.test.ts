import { describe, expect, it } from "vitest";
import { ExpenseLine } from "../../../src/domain/claims/expense-line.js";
import { Money } from "../../../src/domain/common/money.js";
import { amountLine, caught, distanceLine, mileageCategory, policy, standardCategory, Yesterday } from "../support/builders.js";

describe("ExpenseLine", () => {
  it("keeps what was entered on a standard line", () => {
    const line = ExpenseLine.create(standardCategory(), amountLine(12.35, { description: " Lunch ", hasReceipt: false }));
    expect([line.categoryId, line.expenseDate, line.description, line.amount, line.distanceKm, line.mileageRatePerKm, line.hasReceipt]).toEqual([
      3,
      Yesterday,
      "Lunch",
      12.35,
      null,
      null,
      false,
    ]);
  });

  it("keeps the distance and the rate used on a mileage line", () => {
    const line = ExpenseLine.create(mileageCategory(0.45), distanceLine(120));
    expect([line.amount, line.distanceKm, line.mileageRatePerKm]).toEqual([54, 120, 0.45]);
  });

  it("does not change a mileage amount when the rate changes later", () => {
    const category = mileageCategory(0.45);
    const line = ExpenseLine.create(category, distanceLine(100));
    category.changePolicy(policy({ mileageRatePerKm: 0.6 }));
    expect([line.amount, line.mileageRatePerKm]).toEqual([45, 0.45]);
  });

  it("needs an amount on a standard line", () => {
    const error = caught(() => ExpenseLine.create(standardCategory(), amountLine(null)));
    expect([error.code, error.message]).toEqual(["amount_required", "Amount is required."]);
  });

  it("does not take a distance on a standard line", () => {
    const error = caught(() => ExpenseLine.create(standardCategory(), amountLine(10, { distanceKm: 5 })));
    expect([error.code, error.message]).toEqual(["distance_not_allowed", "Only mileage lines take a distance."]);
  });

  it.each([
    [0, "Amount must be greater than zero."],
    [-3, "Amount must be greater than zero."],
    [10.005, "Amount can have at most 2 decimals."],
  ])("refuses a standard amount of %d", (amount, message) => {
    const error = caught(() => ExpenseLine.create(standardCategory(), amountLine(amount)));
    expect([error.code, error.message]).toEqual(["invalid_amount", message]);
  });

  it("does not take an amount on a mileage line", () => {
    const error = caught(() => ExpenseLine.create(mileageCategory(), distanceLine(10, { amount: 5 })));
    expect(error.code).toBe("mileage_amount_not_allowed");
  });

  it.each([null, 0, -1])("needs a positive distance on a mileage line, not %s", (distance) => {
    const error = caught(() => ExpenseLine.create(mileageCategory(), distanceLine(distance)));
    expect([error.code, error.message]).toEqual(["distance_required", "Mileage lines need a distance greater than zero."]);
  });

  it("has an upper limit on a mileage distance", () => {
    const error = caught(() => ExpenseLine.create(mileageCategory(), distanceLine(5000.01)));
    expect([error.code, error.message]).toEqual(["distance_too_large", "A single mileage line cannot exceed 5000 km."]);
  });

  it("accepts a distance at the upper limit", () => {
    expect(ExpenseLine.create(mileageCategory(0.45), distanceLine(5000)).amount).toBe(2250);
  });

  it("allows at most two decimals in a distance", () => {
    const error = caught(() => ExpenseLine.create(mileageCategory(), distanceLine(10.125)));
    expect([error.code, error.message]).toEqual(["invalid_distance", "Distance can have at most 2 decimals."]);
  });

  it("has a maximum description length", () => {
    const error = caught(() => ExpenseLine.create(standardCategory(), amountLine(5, { description: "x".repeat(201) })));
    expect(error.message).toBe("Description must be at most 200 characters.");
  });

  it("cannot use an inactive category", () => {
    const error = caught(() => ExpenseLine.create(standardCategory({}, { active: false }), amountLine(5)));
    expect([error.code, error.message]).toEqual(["category_inactive", "Category MEALS is inactive and cannot be used."]);
  });

  it("leaves the line unchanged when an update fails", () => {
    const line = ExpenseLine.create(standardCategory(), amountLine(10, { description: "Lunch" }));
    caught(() => line.apply(mileageCategory(), distanceLine(9000, { description: "Trip" })));
    expect([line.categoryId, line.description, line.amount, line.distanceKm]).toEqual([3, "Lunch", 10, null]);
  });
});

describe("Money", () => {
  it("formats with a dot and two decimals and no thousands separator", () => {
    expect([Money.format(1234.5), Money.format(0), Money.format(0.005), Money.format(1_000_000)]).toEqual(["1234.50", "0.00", "0.01", "1000000.00"]);
  });

  it("rounds half away from zero", () => {
    expect([Money.round(2.675), Money.round(1.005), Money.round(-1.005)]).toEqual([2.68, 1.01, -1.01]);
  });

  it("checks the scale of an amount", () => {
    expect([Money.hasValidScale(10.1), Money.hasValidScale(10.12), Money.hasValidScale(10.123)]).toEqual([true, true, false]);
  });

  it("returns a valid positive amount", () => {
    expect(Money.requirePositive(0.01, "Amount")).toBe(0.01);
  });
});
