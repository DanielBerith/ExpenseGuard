import { describe, expect, it } from "vitest";
import { ExpensePolicy, type PolicySettings } from "../../../src/domain/categories/expense-category.js";
import type { DateOnly } from "../../../src/domain/common/dates.js";
import {
  ExpensePolicyEvaluator,
  type PolicyCategory,
  type PolicyCheckInput,
  type PolicyLine,
  type PriorSpend,
} from "../../../src/domain/policies/policy-evaluator.js";
import { policy, Today, Yesterday } from "../support/builders.js";

const evaluator = new ExpensePolicyEvaluator();
const tomorrow: DateOnly = "2026-03-17";
const earlier: DateOnly = "2026-03-10";

const meals = 1;
const taxi = 2;

function category(id: number, name: string, settings: Partial<PolicySettings>, isActive = true): PolicyCategory {
  return { id, name, isActive, policy: ExpensePolicy.create("Standard", policy(settings)) };
}

const defaultCategories = [
  category(meals, "Meals", { maxPerLine: 60, dailyLimit: 100, receiptRequiredAbove: 25 }),
  category(taxi, "Taxi", { maxPerLine: 200 }),
];

let nextLineId = 1;

function line(categoryId: number, amount: number, options: { date?: DateOnly; receipt?: boolean; id?: number } = {}): PolicyLine {
  return {
    lineId: options.id ?? nextLineId++,
    categoryId,
    expenseDate: options.date ?? Yesterday,
    amount,
    hasReceipt: options.receipt ?? true,
  };
}

function evaluate(lines: PolicyLine[], options: { active?: boolean; categories?: PolicyCategory[]; prior?: PriorSpend[] } = {}) {
  const input: PolicyCheckInput = {
    employeeIsActive: options.active ?? true,
    today: Today,
    lines,
    categories: new Map((options.categories ?? defaultCategories).map((c) => [c.id, c])),
    priorSpend: options.prior ?? [],
  };
  return evaluator.evaluate(input).violations;
}

function codes(lines: PolicyLine[], options: Parameters<typeof evaluate>[1] = {}): string[] {
  return evaluate(lines, options).map((v) => v.code);
}

describe("ExpensePolicyEvaluator", () => {
  it("does not let an empty claim be submitted", () => {
    expect(evaluate([])).toEqual([
      {
        code: "empty_claim",
        message: "A claim needs at least one line before it can be submitted.",
        lineIds: [],
        categoryId: null,
        expenseDate: null,
        amount: null,
        limit: null,
      },
    ]);
  });

  it("reports both an inactive employee and an empty claim", () => {
    expect(codes([], { active: false })).toEqual(["employee_inactive", "empty_claim"]);
  });

  it("reports an inactive employee even when the lines are fine", () => {
    const violations = evaluate([line(meals, 10)], { active: false });
    expect(violations.map((v) => [v.code, v.message])).toEqual([["employee_inactive", "The employee is inactive and cannot submit claims."]]);
  });

  it("passes a claim within every limit", () => {
    expect(evaluate([line(meals, 20), line(taxi, 150)])).toEqual([]);
  });

  it("reports a line above the maximum with its amount and limit", () => {
    const [violation] = evaluate([line(meals, 75, { id: 4 })]);
    expect(violation).toEqual({
      code: "max_per_line_exceeded",
      message: "Line 4: 75.00 is more than the Meals maximum of 60.00 per line.",
      lineIds: [4],
      categoryId: meals,
      expenseDate: Yesterday,
      amount: 75,
      limit: 60,
    });
  });

  it("passes a line exactly at the maximum", () => {
    expect(evaluate([line(meals, 60)])).toEqual([]);
  });

  it("reports a missing receipt above the threshold", () => {
    const [violation] = evaluate([line(meals, 30, { receipt: false, id: 9 })]);
    expect([violation?.code, violation?.message, violation?.limit]).toEqual(["receipt_missing", "Line 9: a receipt is required for Meals amounts above 25.00.", 25]);
  });

  it("does not need a receipt at the threshold", () => {
    expect(evaluate([line(meals, 25, { receipt: false })])).toEqual([]);
  });

  it("passes a line with a receipt above the threshold", () => {
    expect(evaluate([line(meals, 30, { receipt: true })])).toEqual([]);
  });

  it("reports an expense dated after today", () => {
    const [violation] = evaluate([line(taxi, 10, { date: tomorrow, id: 3 })]);
    expect([violation?.code, violation?.message]).toEqual(["future_date", "Line 3: the expense date 2026-03-17 is in the future."]);
  });

  it("accepts an expense dated today", () => {
    expect(evaluate([line(taxi, 10, { date: Today })])).toEqual([]);
  });

  it("reports a line in an inactive category", () => {
    const categories = [category(meals, "Meals", {}, false)];
    const [violation] = evaluate([line(meals, 10, { id: 2 })], { categories });
    expect([violation?.code, violation?.message]).toEqual(["category_inactive", "Line 2: category Meals is no longer active."]);
  });

  it("lets one line break several rules", () => {
    const categories = [category(meals, "Meals", { maxPerLine: 60, receiptRequiredAbove: 25 }, false)];
    expect(codes([line(meals, 75, { date: tomorrow, receipt: false })], { categories })).toEqual([
      "category_inactive",
      "future_date",
      "max_per_line_exceeded",
      "receipt_missing",
    ]);
  });

  it("adds up lines on the same day and category for the daily limit", () => {
    const violations = evaluate([line(meals, 50, { id: 2 }), line(meals, 55, { id: 1 })]);
    expect(violations).toEqual([
      {
        code: "daily_limit_exceeded",
        message: `Meals on ${Yesterday}: 105.00 is more than the daily limit of 100.00.`,
        lineIds: [1, 2],
        categoryId: meals,
        expenseDate: Yesterday,
        amount: 105,
        limit: 100,
      },
    ]);
  });

  it("passes a daily total equal to the limit", () => {
    expect(evaluate([line(meals, 50), line(meals, 50)])).toEqual([]);
  });

  it("applies the daily limit per day", () => {
    expect(evaluate([line(meals, 55, { date: earlier }), line(meals, 55)])).toEqual([]);
  });

  it("applies the daily limit per category", () => {
    const categories = [...defaultCategories, category(3, "Snacks", { dailyLimit: 100 })];
    expect(evaluate([line(meals, 55), line(3, 55)], { categories })).toEqual([]);
  });

  it("reports each day over the limit separately, by date", () => {
    const violations = evaluate([line(meals, 55), line(meals, 55), line(meals, 55, { date: earlier }), line(meals, 55, { date: earlier })]);
    expect(violations.map((v) => [v.code, v.expenseDate])).toEqual([
      ["daily_limit_exceeded", earlier],
      ["daily_limit_exceeded", Yesterday],
    ]);
  });

  it("counts spending on other claims towards the daily limit", () => {
    const [violation] = evaluate([line(meals, 40)], { prior: [{ categoryId: meals, expenseDate: Yesterday, amount: 70 }] });
    expect([violation?.amount, violation?.message]).toEqual([
      110,
      `Meals on ${Yesterday}: 110.00 including 70.00 on other claims is more than the daily limit of 100.00.`,
    ]);
  });

  it("does not count spending on other days or categories", () => {
    const prior: PriorSpend[] = [
      { categoryId: meals, expenseDate: earlier, amount: 90 },
      { categoryId: taxi, expenseDate: Yesterday, amount: 90 },
    ];
    expect(evaluate([line(meals, 40)], { prior })).toEqual([]);
  });

  it("ignores daily totals in a category without a daily limit", () => {
    expect(evaluate([line(taxi, 150), line(taxi, 150)], { prior: [{ categoryId: taxi, expenseDate: Yesterday, amount: 1000 }] })).toEqual([]);
  });

  it("puts line violations before daily limit violations", () => {
    expect(codes([line(meals, 75), line(meals, 40)])).toEqual(["max_per_line_exceeded", "daily_limit_exceeded"]);
  });

  it("checks lines in date then id order", () => {
    const violations = evaluate([
      line(meals, 70, { id: 5 }),
      line(meals, 70, { id: 3, date: earlier }),
      line(meals, 70, { id: 1 }),
    ]);
    expect(violations.filter((v) => v.code === "max_per_line_exceeded").map((v) => v.lineIds[0])).toEqual([3, 1, 5]);
  });

  it("treats a line with a category that was not supplied as a programming error", () => {
    expect(() => evaluate([line(99, 10)])).toThrow("Category 99 was not supplied to the policy check.");
  });

  it("formats numbers the same way whatever the locale", () => {
    const categories = [category(meals, "Meals", { maxPerLine: 1000 })];
    expect(evaluate([line(meals, 1234.5, { id: 1 })], { categories })[0]?.message).toBe("Line 1: 1234.50 is more than the Meals maximum of 1000.00 per line.");
  });

  it("returns no violations for a claim that passes", () => {
    expect(evaluator.evaluate({ employeeIsActive: true, today: Today, lines: [line(taxi, 1)], categories: new Map([[taxi, defaultCategories[1]!]]), priorSpend: [] })).toEqual({
      violations: [],
    });
  });
});
