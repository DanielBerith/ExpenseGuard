import { ExpenseCategory, type PolicySettings } from "../../../src/domain/categories/expense-category.js";
import { ExpenseClaim } from "../../../src/domain/claims/expense-claim.js";
import type { LineDetails } from "../../../src/domain/claims/expense-line.js";
import type { DateOnly } from "../../../src/domain/common/dates.js";
import { Employee } from "../../../src/domain/employees/employee.js";

export const Now = new Date("2026-03-16T09:00:00Z");
export const Today: DateOnly = "2026-03-16";
export const Yesterday: DateOnly = "2026-03-15";

export const noLimits: PolicySettings = { maxPerLine: null, dailyLimit: null, receiptRequiredAbove: null, mileageRatePerKm: null };

export function policy(settings: Partial<PolicySettings> = {}): PolicySettings {
  return { ...noLimits, ...settings };
}

export function employee(options: { id?: number; active?: boolean } = {}): Employee {
  return Employee.restore({
    id: options.id ?? 7,
    version: 1,
    employeeNumber: "E001",
    displayName: "Employee 001",
    email: "user1@example.com",
    department: "Department A",
    isActive: options.active ?? true,
  });
}

export function standardCategory(settings: Partial<PolicySettings> = {}, options: { id?: number; active?: boolean } = {}): ExpenseCategory {
  return ExpenseCategory.restore({
    id: options.id ?? 3,
    version: 1,
    code: "MEALS",
    name: "Meals",
    kind: "Standard",
    policy: policy(settings),
    isActive: options.active ?? true,
  });
}

export function mileageCategory(rate = 0.45, options: { id?: number } = {}): ExpenseCategory {
  return ExpenseCategory.restore({
    id: options.id ?? 4,
    version: 1,
    code: "MILEAGE",
    name: "Mileage",
    kind: "Mileage",
    policy: policy({ mileageRatePerKm: rate }),
    isActive: true,
  });
}

export function amountLine(amount: number | null, overrides: Partial<LineDetails> = {}): LineDetails {
  return { expenseDate: Yesterday, description: "Lunch", amount, distanceKm: null, hasReceipt: true, ...overrides };
}

export function distanceLine(distanceKm: number | null, overrides: Partial<LineDetails> = {}): LineDetails {
  return { expenseDate: Yesterday, description: "Trip", amount: null, distanceKm, hasReceipt: false, ...overrides };
}

/** A stored draft claim, so messages carry a real id and lines can be given ids. */
export function draftClaim(id = 12): ExpenseClaim {
  return ExpenseClaim.restore(
    {
      id,
      version: 1,
      employeeId: 7,
      title: "Site visit",
      status: "Draft",
      total: 0,
      createdAt: Now,
      updatedAt: Now,
      submittedAt: null,
      decidedAt: null,
      paidAt: null,
      paymentReference: null,
    },
    [],
    [],
  );
}

/** Gives every line without an id the next free one, as saving would. */
export function assignLineIds(claim: ExpenseClaim): void {
  let next = Math.max(0, ...claim.lines.map((line) => line.id)) + 1;
  for (const line of claim.lines) {
    if (line.isNew) {
      line.assignId(next++);
    }
  }
}

export const passed = { violations: [] };

/** Runs <action> and returns the error it throws, failing when it does not throw. */
export function caught(action: () => unknown): any {
  try {
    action();
  } catch (error) {
    return error;
  }
  throw new Error("Expected an error to be thrown.");
}
