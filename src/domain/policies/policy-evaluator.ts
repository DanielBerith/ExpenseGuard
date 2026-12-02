import type { ExpensePolicy } from "../categories/expense-category.js";
import type { DateOnly } from "../common/dates.js";
import { BusinessRuleError } from "../common/errors.js";
import { Money } from "../common/money.js";
import { sumBy } from "../common/numbers.js";

export const ViolationCodes = {
  emptyClaim: "empty_claim",
  employeeInactive: "employee_inactive",
  categoryInactive: "category_inactive",
  futureDate: "future_date",
  maxPerLineExceeded: "max_per_line_exceeded",
  receiptMissing: "receipt_missing",
  dailyLimitExceeded: "daily_limit_exceeded",
} as const;

/** One broken rule. lineIds lists the lines involved; it is empty for rules about the whole claim. */
export interface PolicyViolation {
  code: string;
  message: string;
  lineIds: number[];
  categoryId: number | null;
  expenseDate: DateOnly | null;
  amount: number | null;
  limit: number | null;
}

export interface PolicyLine {
  lineId: number;
  categoryId: number;
  expenseDate: DateOnly;
  amount: number;
  hasReceipt: boolean;
}

export interface PolicyCategory {
  id: number;
  name: string;
  isActive: boolean;
  policy: ExpensePolicy;
}

/** Spending already claimed on the employee's other submitted, approved or paid claims. */
export interface PriorSpend {
  categoryId: number;
  expenseDate: DateOnly;
  amount: number;
}

export interface PolicyCheckInput {
  employeeIsActive: boolean;
  today: DateOnly;
  lines: readonly PolicyLine[];
  categories: ReadonlyMap<number, PolicyCategory>;
  priorSpend: readonly PriorSpend[];
}

export interface PolicyCheckResult {
  violations: PolicyViolation[];
}

export class PolicyViolationError extends BusinessRuleError {
  readonly violations: readonly PolicyViolation[];

  constructor(violations: readonly PolicyViolation[]) {
    const count = violations.length;
    super("policy_violation", `The claim breaks expense policy (${count} violation${count === 1 ? "" : "s"}).`, {
      title: "The claim breaks expense policy.",
      extensions: { violations },
    });
    this.violations = violations;
  }
}

function violation(code: string, message: string, details: Partial<Omit<PolicyViolation, "code" | "message">> = {}): PolicyViolation {
  return {
    code,
    message,
    lineIds: details.lineIds ?? [],
    categoryId: details.categoryId ?? null,
    expenseDate: details.expenseDate ?? null,
    amount: details.amount ?? null,
    limit: details.limit ?? null,
  };
}

/** Checks the lines of a claim against the policy of each line's category. */
export class ExpensePolicyEvaluator {
  evaluate(input: PolicyCheckInput): PolicyCheckResult {
    const violations: PolicyViolation[] = [];
    if (!input.employeeIsActive) {
      violations.push(violation(ViolationCodes.employeeInactive, "The employee is inactive and cannot submit claims."));
    }
    if (input.lines.length === 0) {
      violations.push(violation(ViolationCodes.emptyClaim, "A claim needs at least one line before it can be submitted."));
      return { violations };
    }
    const ordered = [...input.lines].sort((a, b) => a.expenseDate.localeCompare(b.expenseDate) || a.lineId - b.lineId);
    for (const line of ordered) {
      this.#checkLine(line, categoryOf(line, input), input.today, violations);
    }
    this.#checkDailyLimits(input, violations);
    return { violations };
  }

  #checkLine(line: PolicyLine, category: PolicyCategory, today: DateOnly, violations: PolicyViolation[]): void {
    const where = { lineIds: [line.lineId], categoryId: category.id, expenseDate: line.expenseDate };
    if (!category.isActive) {
      violations.push(violation(ViolationCodes.categoryInactive, `Line ${line.lineId}: category ${category.name} is no longer active.`, where));
    }
    if (line.expenseDate > today) {
      violations.push(violation(ViolationCodes.futureDate, `Line ${line.lineId}: the expense date ${line.expenseDate} is in the future.`, where));
    }
    const max = category.policy.maxPerLine;
    if (max !== null && category.policy.exceedsMaxPerLine(line.amount)) {
      violations.push(
        violation(
          ViolationCodes.maxPerLineExceeded,
          `Line ${line.lineId}: ${Money.format(line.amount)} is more than the ${category.name} maximum of ${Money.format(max)} per line.`,
          { ...where, amount: line.amount, limit: max },
        ),
      );
    }
    const threshold = category.policy.receiptRequiredAbove;
    if (threshold !== null && category.policy.isReceiptRequired(line.amount) && !line.hasReceipt) {
      violations.push(
        violation(
          ViolationCodes.receiptMissing,
          `Line ${line.lineId}: a receipt is required for ${category.name} amounts above ${Money.format(threshold)}.`,
          { ...where, amount: line.amount, limit: threshold },
        ),
      );
    }
  }

  #checkDailyLimits(input: PolicyCheckInput, violations: PolicyViolation[]): void {
    const days = new Map<string, PolicyLine[]>();
    for (const line of input.lines) {
      const key = `${line.expenseDate}|${String(line.categoryId).padStart(10, "0")}`;
      days.set(key, [...(days.get(key) ?? []), line]);
    }
    for (const key of [...days.keys()].sort()) {
      const lines = days.get(key) ?? [];
      const first = lines[0];
      if (!first) {
        continue;
      }
      const category = categoryOf(first, input);
      const limit = category.policy.dailyLimit;
      if (limit === null) {
        continue;
      }
      const claimed = sumBy(lines, (l) => l.amount);
      const alreadyClaimed = sumBy(
        input.priorSpend.filter((p) => p.categoryId === first.categoryId && p.expenseDate === first.expenseDate),
        (p) => p.amount,
      );
      const total = Money.round(claimed + alreadyClaimed);
      if (total <= limit) {
        continue;
      }
      const message =
        alreadyClaimed > 0
          ? `${category.name} on ${first.expenseDate}: ${Money.format(total)} including ${Money.format(alreadyClaimed)} on other claims is more than the daily limit of ${Money.format(limit)}.`
          : `${category.name} on ${first.expenseDate}: ${Money.format(total)} is more than the daily limit of ${Money.format(limit)}.`;
      violations.push(
        violation(ViolationCodes.dailyLimitExceeded, message, {
          lineIds: lines.map((l) => l.lineId).sort((a, b) => a - b),
          categoryId: category.id,
          expenseDate: first.expenseDate,
          amount: total,
          limit,
        }),
      );
    }
  }
}

function categoryOf(line: PolicyLine, input: PolicyCheckInput): PolicyCategory {
  const category = input.categories.get(line.categoryId);
  if (!category) {
    throw new Error(`Category ${line.categoryId} was not supplied to the policy check.`);
  }
  return category;
}
