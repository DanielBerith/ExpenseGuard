import { describe, expect, it } from "vitest";
import type { z } from "zod";
import { categoryQuery, createCategoryRequest, updateCategoryRequest } from "../../../src/application/categories/category-service.js";
import {
  approveClaimRequest,
  claimQuery,
  createClaimRequest,
  lineAmountCheck,
  lineRequest,
  payClaimRequest,
  rejectClaimRequest,
  updateClaimRequest,
} from "../../../src/application/claims/claim-contracts.js";
import { RequestValidationError, type FieldErrors } from "../../../src/application/common/errors.js";
import { parse, type CrossCheck } from "../../../src/application/common/validation.js";
import { createEmployeeRequest, employeeQuery, updateEmployeeRequest } from "../../../src/application/employees/employee-service.js";
import { monthlyTotalsQuery } from "../../../src/application/reports/report-service.js";

function errorsOf(schema: z.ZodType, input: unknown, crossCheck?: CrossCheck): FieldErrors {
  try {
    parse(schema, input, crossCheck);
    return {};
  } catch (error) {
    if (error instanceof RequestValidationError) {
      return error.errors;
    }
    throw error;
  }
}

const employee = { employeeNumber: "E-001", displayName: "Employee 001", email: "user1@example.com", department: "Department A" };

describe("employee requests", () => {
  it("accepts a valid request and trims it", () => {
    expect(parse(createEmployeeRequest, { ...employee, displayName: "  Employee 001  " }).displayName).toBe("Employee 001");
  });

  it("requires every field", () => {
    expect(errorsOf(createEmployeeRequest, {})).toEqual({
      employeeNumber: ["Required."],
      displayName: ["Required."],
      email: ["Required."],
      department: ["Required."],
    });
  });

  it.each(["E 001", "E_001", "E/1", "É1"])("allows letters, digits and dashes only in an employee number, not %s", (number) => {
    expect(errorsOf(createEmployeeRequest, { ...employee, employeeNumber: number })).toEqual({ employeeNumber: ["Can only contain letters, digits and dashes."] });
  });

  it.each(["user1", "user1@", "@example.com", "user 1@example.com", "user1@example"])("needs a valid email, not %s", (email) => {
    expect(errorsOf(createEmployeeRequest, { ...employee, email })).toEqual({ email: ["Must be a valid email address."] });
  });

  it("checks the name, email and department on update", () => {
    expect(errorsOf(updateEmployeeRequest, { displayName: "x".repeat(101), email: "x", department: 5 })).toEqual({
      displayName: ["Must be at most 100 characters."],
      email: ["Must be a valid email address."],
      department: ["Must be text."],
    });
  });

  it("limits the search length and the paging", () => {
    expect(errorsOf(employeeQuery, { search: "x".repeat(101), page: "0", pageSize: "101", isActive: "maybe" })).toEqual({
      search: ["Must be at most 100 characters."],
      page: ["Must be between 1 and 100000."],
      pageSize: ["Must be between 1 and 100."],
      isActive: ["Must be true or false."],
    });
  });
});

const category = { code: "MEALS", name: "Meals", kind: "Standard", maxPerLine: 60, dailyLimit: 100, receiptRequiredAbove: 25, mileageRatePerKm: null };

describe("category requests", () => {
  it("accepts a valid request", () => {
    expect(parse(createCategoryRequest, category)).toEqual(category);
  });

  it("requires the code, name and kind", () => {
    expect(errorsOf(createCategoryRequest, {})).toEqual({ code: ["Required."], name: ["Required."], kind: ["Required."] });
  });

  it.each(["A", "ME ALS", "ME.ALS", "x".repeat(21)])("needs a code of two or more safe characters, not %s", (code) => {
    expect(Object.keys(errorsOf(createCategoryRequest, { ...category, code }))).toEqual(["code"]);
  });

  it("accepts underscores and dashes in a code", () => {
    expect(parse(createCategoryRequest, { ...category, code: "air_fare-1" }).code).toBe("air_fare-1");
  });

  it("rejects an unknown kind", () => {
    expect(errorsOf(createCategoryRequest, { ...category, kind: "Travel" })).toEqual({ kind: ["Must be one of: Standard, Mileage."] });
  });

  it("needs positive money values for the limits", () => {
    expect(errorsOf(createCategoryRequest, { ...category, maxPerLine: 0, dailyLimit: 1_000_000.01, receiptRequiredAbove: 1.234 })).toEqual({
      maxPerLine: ["Must be greater than 0."],
      dailyLimit: ["Must be at most 1000000."],
      receiptRequiredAbove: ["Can have at most 2 decimals."],
    });
  });

  it("allows a receipt threshold of zero", () => {
    expect(parse(createCategoryRequest, { ...category, receiptRequiredAbove: 0 }).receiptRequiredAbove).toBe(0);
  });

  it.each([
    [0.4512, true],
    [100, true],
    [0.45123, false],
    [0, false],
    [100.01, false],
  ])("checks a mileage rate of %d", (rate, valid) => {
    const errors = errorsOf(createCategoryRequest, { ...category, kind: "Mileage", mileageRatePerKm: rate });
    expect(Object.keys(errors).length === 0).toBe(valid);
  });

  it("leaves a mismatch between kind and rate to the domain", () => {
    expect(errorsOf(createCategoryRequest, { ...category, kind: "Standard", mileageRatePerKm: 0.45 })).toEqual({});
  });

  it("needs a name on update and checks the limits", () => {
    expect(errorsOf(updateCategoryRequest, { name: " ", maxPerLine: -1 })).toEqual({ name: ["Required."], maxPerLine: ["Must be greater than 0."] });
  });

  it("rejects an unknown kind in a query and accepts any case", () => {
    expect(errorsOf(categoryQuery, { kind: "Travel" })).toEqual({ kind: ["Must be one of: Standard, Mileage."] });
    expect(parse(categoryQuery, { kind: "mileage" }).kind).toBe("Mileage");
  });
});

const line = { categoryId: 3, expenseDate: "2026-03-15", description: "Lunch", amount: 12.5, distanceKm: null, hasReceipt: true };
const lineErrors = (input: unknown) => errorsOf(lineRequest, input, lineAmountCheck);

describe("claim requests", () => {
  it("needs an employee and a title to create", () => {
    expect(errorsOf(createClaimRequest, { employeeId: 0, title: "" })).toEqual({ employeeId: ["Must be a positive number."], title: ["Required."] });
  });

  it("has a maximum title length", () => {
    expect(errorsOf(createClaimRequest, { employeeId: 1, title: "x".repeat(151) })).toEqual({ title: ["Must be at most 150 characters."] });
  });

  it("needs a title to update", () => {
    expect(errorsOf(updateClaimRequest, {})).toEqual({ title: ["Required."] });
  });

  it("accepts a valid line", () => {
    expect(lineErrors(line)).toEqual({});
  });

  it("needs a category, a date and a description on a line", () => {
    const errors = lineErrors({ ...line, categoryId: null, expenseDate: "15/03/2026", description: "" });
    expect(errors).toEqual({ categoryId: ["Required."], expenseDate: ["Must be a date in the form yyyy-mm-dd."], description: ["Required."] });
  });

  it("rejects a line dated before 2000", () => {
    expect(lineErrors({ ...line, expenseDate: "1999-12-31" })).toEqual({ expenseDate: ["Must be between 2000-01-01 and 2100-12-31."] });
  });

  it("needs an amount or a distance", () => {
    expect(lineErrors({ ...line, amount: null })).toEqual({ amount: ["Give an amount, or a distance for mileage."] });
  });

  it("does not take both an amount and a distance", () => {
    expect(lineErrors({ ...line, distanceKm: 10 })).toEqual({ amount: ["Give either an amount or a distance, not both."] });
  });

  it("accepts a line with only a distance", () => {
    expect(lineErrors({ ...line, amount: null, distanceKm: 42.5 })).toEqual({});
  });

  it.each([
    [0, "Must be greater than 0."],
    [-1, "Must be greater than 0."],
    [10.001, "Can have at most 2 decimals."],
    [1_000_000.01, "Must be at most 1000000."],
  ])("needs a sensible money amount, not %d", (amount, message) => {
    expect(lineErrors({ ...line, amount })).toEqual({ amount: [message] });
  });

  it("does not take a distance above the maximum", () => {
    expect(lineErrors({ ...line, amount: null, distanceKm: 5000.01 })).toEqual({ distanceKm: ["Must be at most 5000."] });
  });

  it("treats a missing receipt flag as no receipt", () => {
    const { hasReceipt, ...rest } = line;
    expect(hasReceipt).toBe(true);
    expect(parse(lineRequest, rest, lineAmountCheck).hasReceipt).toBe(false);
  });

  it("needs a reason to reject", () => {
    expect(errorsOf(rejectClaimRequest, { reason: "   " })).toEqual({ reason: ["Required."] });
    expect(errorsOf(rejectClaimRequest, undefined)).toEqual({ reason: ["Required."] });
  });

  it("has maximum lengths for the approval comment and payment reference", () => {
    expect(errorsOf(approveClaimRequest, { comment: "x".repeat(501) })).toEqual({ comment: ["Must be at most 500 characters."] });
    expect(errorsOf(payClaimRequest, { paymentReference: "x".repeat(51) })).toEqual({ paymentReference: ["Must be at most 50 characters."] });
    expect(parse(approveClaimRequest, undefined).comment).toBeNull();
  });

  it("checks dates, totals and status in a query", () => {
    expect(errorsOf(claimQuery, { submittedFrom: "2026-3-1", minTotal: "abc", status: "Closed" })).toEqual({
      submittedFrom: ["Must be a date in the form yyyy-mm-dd."],
      minTotal: ["Must be a number."],
      status: ["Must be one of: Draft, Submitted, Approved, Rejected, Paid."],
    });
    expect(errorsOf(claimQuery, { submittedFrom: "2026-03-10", submittedTo: "2026-03-09" })).toEqual({ submittedTo: ["Must be on or after submittedFrom."] });
  });

  it("does not allow negative totals in a query", () => {
    expect(errorsOf(claimQuery, { minTotal: "-2", maxTotal: "-1" })).toEqual({ minTotal: ["Must be at least 0."], maxTotal: ["Must be at least 0."] });
  });

  it("takes the last of a repeated query value", () => {
    expect(parse(claimQuery, { status: ["Draft", "Paid"] }).status).toBe("Paid");
  });
});

describe("monthly totals query", () => {
  it("is valid without values", () => {
    expect(errorsOf(monthlyTotalsQuery, {})).toEqual({});
  });

  it("needs a year when a month is given", () => {
    expect(errorsOf(monthlyTotalsQuery, { month: "2" })).toEqual({ year: ["Required when month is given."] });
  });

  it.each([
    ["1999", "1", "year", "Must be between 2000 and 2100."],
    ["2101", "1", "year", "Must be between 2000 and 2100."],
    ["2026", "0", "month", "Must be between 1 and 12."],
    ["2026", "13", "month", "Must be between 1 and 12."],
  ])("needs year %s and month %s in range", (year, month, field, message) => {
    expect(errorsOf(monthlyTotalsQuery, { year, month })).toEqual({ [field]: [message] });
  });

  it("needs positive ids for the filters", () => {
    expect(errorsOf(monthlyTotalsQuery, { employeeId: "0", categoryId: "-3" })).toEqual({
      employeeId: ["Must be a positive number."],
      categoryId: ["Must be a positive number."],
    });
  });
});
