import type { CategoryKind } from "../../domain/categories/expense-category.js";
import { ExpenseCategory } from "../../domain/categories/expense-category.js";
import { ClaimDecision, ExpenseClaim, type ClaimStatus, type DecisionOutcome } from "../../domain/claims/expense-claim.js";
import { ExpenseLine } from "../../domain/claims/expense-line.js";
import { Employee } from "../../domain/employees/employee.js";
import type { AggregateMapping, ChildMapping } from "./change-tracker.js";
import { categories, claimDecisions, claims, employees, expenseLines } from "./schema.js";

type EmployeeRow = typeof employees.$inferSelect;
type CategoryRow = typeof categories.$inferSelect;
type ClaimRow = typeof claims.$inferSelect;
type LineRow = typeof expenseLines.$inferSelect;
type DecisionRow = typeof claimDecisions.$inferSelect;

function iso(moment: Date | null): string | null {
  return moment === null ? null : moment.toISOString();
}

function moment(value: string | null): Date | null {
  return value === null ? null : new Date(value);
}

export const employeeMapping: AggregateMapping<Employee> = {
  entityType: "Employee",
  table: employees,
  row: (e) => ({
    employeeNumber: e.employeeNumber,
    displayName: e.displayName,
    email: e.email,
    department: e.department,
    isActive: e.isActive,
  }),
};

export function restoreEmployee(row: EmployeeRow): Employee {
  return Employee.restore(row);
}

export const categoryMapping: AggregateMapping<ExpenseCategory> = {
  entityType: "ExpenseCategory",
  table: categories,
  row: (c) => ({
    code: c.code,
    name: c.name,
    kind: c.kind,
    maxPerLine: c.policy.maxPerLine,
    dailyLimit: c.policy.dailyLimit,
    receiptRequiredAbove: c.policy.receiptRequiredAbove,
    mileageRatePerKm: c.policy.mileageRatePerKm,
    isActive: c.isActive,
  }),
};

export function restoreCategory(row: CategoryRow): ExpenseCategory {
  return ExpenseCategory.restore({
    id: row.id,
    version: row.version,
    code: row.code,
    name: row.name,
    kind: row.kind as CategoryKind,
    policy: {
      maxPerLine: row.maxPerLine,
      dailyLimit: row.dailyLimit,
      receiptRequiredAbove: row.receiptRequiredAbove,
      mileageRatePerKm: row.mileageRatePerKm,
    },
    isActive: row.isActive,
  });
}

const lineMapping: ChildMapping<ExpenseClaim> = {
  entityType: "ExpenseLine",
  table: expenseLines,
  rows: (claim) =>
    claim.lines.map((line) => ({
      entity: line,
      row: {
        claimId: claim.id,
        categoryId: line.categoryId,
        expenseDate: line.expenseDate,
        description: line.description,
        amount: line.amount,
        distanceKm: line.distanceKm,
        mileageRatePerKm: line.mileageRatePerKm,
        hasReceipt: line.hasReceipt,
      },
    })),
};

const decisionMapping: ChildMapping<ExpenseClaim> = {
  entityType: "ClaimDecision",
  table: claimDecisions,
  rows: (claim) =>
    claim.decisions.map((decision) => ({
      entity: decision,
      row: {
        claimId: claim.id,
        level: decision.level,
        outcome: decision.outcome,
        decidedBy: decision.decidedBy,
        comment: decision.comment,
        decidedAt: decision.decidedAt.toISOString(),
      },
    })),
};

export const claimMapping: AggregateMapping<ExpenseClaim> = {
  entityType: "ExpenseClaim",
  table: claims,
  row: (c) => ({
    employeeId: c.employeeId,
    title: c.title,
    status: c.status,
    total: c.total,
    createdAt: c.createdAt.toISOString(),
    updatedAt: c.updatedAt.toISOString(),
    submittedAt: iso(c.submittedAt),
    decidedAt: iso(c.decidedAt),
    paidAt: iso(c.paidAt),
    paymentReference: c.paymentReference,
  }),
  children: [lineMapping, decisionMapping],
};

export function restoreClaim(row: ClaimRow, lines: readonly LineRow[], decisions: readonly DecisionRow[]): ExpenseClaim {
  return ExpenseClaim.restore(
    {
      id: row.id,
      version: row.version,
      employeeId: row.employeeId,
      title: row.title,
      status: row.status as ClaimStatus,
      total: row.total,
      createdAt: new Date(row.createdAt),
      updatedAt: new Date(row.updatedAt),
      submittedAt: moment(row.submittedAt),
      decidedAt: moment(row.decidedAt),
      paidAt: moment(row.paidAt),
      paymentReference: row.paymentReference,
    },
    lines.map((line) =>
      ExpenseLine.restore({
        id: line.id,
        categoryId: line.categoryId,
        expenseDate: line.expenseDate,
        description: line.description,
        amount: line.amount,
        distanceKm: line.distanceKm,
        mileageRatePerKm: line.mileageRatePerKm,
        hasReceipt: line.hasReceipt,
      }),
    ),
    decisions.map((decision) =>
      ClaimDecision.restore({
        id: decision.id,
        level: decision.level,
        outcome: decision.outcome as DecisionOutcome,
        decidedBy: decision.decidedBy,
        comment: decision.comment,
        decidedAt: new Date(decision.decidedAt),
      }),
    ),
  );
}
