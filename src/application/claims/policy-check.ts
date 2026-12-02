import type { ClaimStatus, ExpenseClaim } from "../../domain/claims/expense-claim.js";
import { dateOf } from "../../domain/common/dates.js";
import { ExpensePolicyEvaluator, type PolicyCategory, type PolicyCheckResult } from "../../domain/policies/policy-evaluator.js";
import type { Transaction } from "../common/ports.js";
import { found, type Repositories } from "../repositories.js";

/** Statuses whose lines count towards an employee's daily limits. */
export const CountedStatuses: readonly ClaimStatus[] = ["Submitted", "Approved", "Paid"];

const evaluator = new ExpensePolicyEvaluator();

/** Gathers what the policy evaluator needs for a claim and runs it. */
export function checkPolicy(tx: Transaction<Repositories>, claim: ExpenseClaim): PolicyCheckResult {
  const employee = found(tx.employees.get(claim.employeeId), "Employee", claim.employeeId);
  const categoryIds = [...new Set(claim.lines.map((line) => line.categoryId))];
  const dates = [...new Set(claim.lines.map((line) => line.expenseDate))];
  const categories = new Map<number, PolicyCategory>();
  for (const [id, category] of tx.categories.byIds(categoryIds)) {
    categories.set(id, { id, name: category.name, isActive: category.isActive, policy: category.policy });
  }
  return evaluator.evaluate({
    employeeIsActive: employee.isActive,
    today: dateOf(tx.now),
    lines: claim.lines.map((line) => ({
      lineId: line.id,
      categoryId: line.categoryId,
      expenseDate: line.expenseDate,
      amount: line.amount,
      hasReceipt: line.hasReceipt,
    })),
    categories,
    priorSpend: tx.claims.priorSpend(claim.employeeId, claim.id, CountedStatuses, categoryIds, dates),
  });
}
