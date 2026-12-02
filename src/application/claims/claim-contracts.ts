import { z } from "zod";
import type { ExpenseCategory } from "../../domain/categories/expense-category.js";
import { ClaimDecision, ClaimStatuses, ExpenseClaim, type ClaimStatus, type DecisionOutcome } from "../../domain/claims/expense-claim.js";
import { ExpenseLine, type LineDetails } from "../../domain/claims/expense-line.js";
import type { DateOnly } from "../../domain/common/dates.js";
import { Money } from "../../domain/common/money.js";
import type { Employee } from "../../domain/employees/employee.js";
import type { PolicyViolation } from "../../domain/policies/policy-evaluator.js";
import {
  boolean,
  checkDateRange,
  date,
  id,
  object,
  optionalNumber,
  optionalText,
  pagingShape,
  query,
  text,
  type CrossCheck,
} from "../common/validation.js";

export const MaxLineAmount = 1_000_000;

export interface ExpenseLineDto {
  id: number;
  categoryId: number;
  categoryCode: string;
  categoryName: string;
  expenseDate: DateOnly;
  description: string;
  amount: number;
  distanceKm: number | null;
  mileageRatePerKm: number | null;
  hasReceipt: boolean;
}

export interface ClaimDecisionDto {
  level: number;
  outcome: DecisionOutcome;
  decidedBy: string;
  comment: string | null;
  decidedAt: Date;
}

export interface ClaimDetailDto {
  id: number;
  employeeId: number;
  employeeNumber: string;
  employeeName: string;
  title: string;
  status: ClaimStatus;
  total: number;
  createdAt: Date;
  updatedAt: Date;
  submittedAt: Date | null;
  decidedAt: Date | null;
  paidAt: Date | null;
  paymentReference: string | null;
  allowedTransitions: ClaimStatus[];
  lines: ExpenseLineDto[];
  decisions: ClaimDecisionDto[];
}

export interface PolicyCheckDto {
  claimId: number;
  passed: boolean;
  violations: PolicyViolation[];
}

export function toLineDto(line: ExpenseLine, category: ExpenseCategory): ExpenseLineDto {
  return {
    id: line.id,
    categoryId: line.categoryId,
    categoryCode: category.code,
    categoryName: category.name,
    expenseDate: line.expenseDate,
    description: line.description,
    amount: line.amount,
    distanceKm: line.distanceKm,
    mileageRatePerKm: line.mileageRatePerKm,
    hasReceipt: line.hasReceipt,
  };
}

export function toDecisionDto(decision: ClaimDecision): ClaimDecisionDto {
  return {
    level: decision.level,
    outcome: decision.outcome,
    decidedBy: decision.decidedBy,
    comment: decision.comment,
    decidedAt: decision.decidedAt,
  };
}

export function toClaimDto(claim: ExpenseClaim, employee: Employee, categories: ReadonlyMap<number, ExpenseCategory>): ClaimDetailDto {
  const lines = [...claim.lines].sort((a, b) => a.expenseDate.localeCompare(b.expenseDate) || a.id - b.id);
  return {
    id: claim.id,
    employeeId: claim.employeeId,
    employeeNumber: employee.employeeNumber,
    employeeName: employee.displayName,
    title: claim.title,
    status: claim.status,
    total: claim.total,
    createdAt: claim.createdAt,
    updatedAt: claim.updatedAt,
    submittedAt: claim.submittedAt,
    decidedAt: claim.decidedAt,
    paidAt: claim.paidAt,
    paymentReference: claim.paymentReference,
    allowedTransitions: ExpenseClaim.transitions.allowedFrom(claim.status),
    lines: lines.map((line) => {
      const category = categories.get(line.categoryId);
      if (!category) {
        throw new Error(`Category ${line.categoryId} of line ${line.id} was not loaded.`);
      }
      return toLineDto(line, category);
    }),
    decisions: [...claim.decisions].sort((a, b) => a.decidedAt.getTime() - b.decidedAt.getTime()).map(toDecisionDto),
  };
}

export const createClaimRequest = object({ employeeId: id(), title: text(ExpenseClaim.TitleMaxLength) });
export const updateClaimRequest = object({ title: text(ExpenseClaim.TitleMaxLength) });

export const lineRequest = object({
  categoryId: id(),
  expenseDate: date(),
  description: text(ExpenseLine.DescriptionMaxLength),
  amount: optionalNumber({ min: 0, max: MaxLineAmount, decimals: Money.decimals }),
  distanceKm: optionalNumber({ min: 0, max: ExpenseLine.MaxDistanceKm, decimals: Money.decimals }),
  hasReceipt: boolean()
    .nullish()
    .transform((value) => value ?? false),
});

function given(value: unknown): boolean {
  return value !== undefined && value !== null;
}

/** A line takes an amount, or a distance for mileage, never both. */
export const lineAmountCheck: CrossCheck = (raw, add) => {
  if (given(raw["amount"]) && given(raw["distanceKm"])) {
    add("amount", "Give either an amount or a distance, not both.");
  }
  if (!given(raw["amount"]) && !given(raw["distanceKm"])) {
    add("amount", "Give an amount, or a distance for mileage.");
  }
};

export function toLineDetails(request: z.output<typeof lineRequest>): LineDetails {
  return {
    expenseDate: request.expenseDate,
    description: request.description,
    amount: request.amount,
    distanceKm: request.distanceKm,
    hasReceipt: request.hasReceipt,
  };
}

export const approveClaimRequest = object({ comment: optionalText(ClaimDecision.CommentMaxLength) });
export const rejectClaimRequest = object({ reason: text(ClaimDecision.CommentMaxLength) });
export const payClaimRequest = object({ paymentReference: optionalText(ExpenseClaim.PaymentReferenceMaxLength) });

export const claimQuery = z
  .object({
    employeeId: query.id(),
    status: query.oneOf(ClaimStatuses),
    search: query.text(100),
    submittedFrom: query.date(),
    submittedTo: query.date(),
    minTotal: query.number({ min: 0, minInclusive: true, decimals: Money.decimals }),
    maxTotal: query.number({ min: 0, minInclusive: true, decimals: Money.decimals }),
    ...pagingShape,
  })
  .superRefine((value, ctx) => {
    checkDateRange(value.submittedFrom, value.submittedTo, ctx, "submittedTo", "submittedFrom");
    if (value.minTotal !== undefined && value.maxTotal !== undefined && value.minTotal > value.maxTotal) {
      ctx.addIssue({ code: "custom", message: "Must be at least minTotal.", path: ["maxTotal"] });
    }
  });
