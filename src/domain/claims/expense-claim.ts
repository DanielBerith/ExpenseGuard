import type { ExpenseCategory } from "../categories/expense-category.js";
import { AggregateRoot, Entity, type DomainEvent } from "../common/entity.js";
import { BusinessRuleError, NotFoundError } from "../common/errors.js";
import { Guard } from "../common/guard.js";
import { sumBy } from "../common/numbers.js";
import { StatusTransitions } from "../common/status-transitions.js";
import type { Employee } from "../employees/employee.js";
import { PolicyViolationError, type PolicyCheckResult } from "../policies/policy-evaluator.js";
import { ExpenseLine, type LineDetails } from "./expense-line.js";

export const ClaimStatuses = ["Draft", "Submitted", "Approved", "Rejected", "Paid"] as const;
export type ClaimStatus = (typeof ClaimStatuses)[number];

export const DecisionOutcomes = ["Approved", "Rejected"] as const;
export type DecisionOutcome = (typeof DecisionOutcomes)[number];

export interface ClaimSubmitted extends DomainEvent {
  type: "ClaimSubmitted";
  claimId: number;
  employeeId: number;
  total: number;
}

export interface ClaimApproved extends DomainEvent {
  type: "ClaimApproved";
  claimId: number;
  employeeId: number;
  total: number;
  approvedBy: string;
}

export interface ClaimRejected extends DomainEvent {
  type: "ClaimRejected";
  claimId: number;
  employeeId: number;
  rejectedBy: string;
  reason: string;
}

export interface DecisionState {
  id: number;
  level: number;
  outcome: DecisionOutcome;
  decidedBy: string;
  comment: string | null;
  decidedAt: Date;
}

/**
 * An approval or rejection. Each carries an approval level so a chain of approvers can be recorded later; today every
 * claim has one level.
 */
export class ClaimDecision extends Entity {
  static readonly DecidedByMaxLength = 100;
  static readonly CommentMaxLength = 500;

  readonly level: number;
  readonly outcome: DecisionOutcome;
  readonly decidedBy: string;
  readonly comment: string | null;
  readonly decidedAt: Date;

  private constructor(state: DecisionState) {
    super(state.id);
    this.level = state.level;
    this.outcome = state.outcome;
    this.decidedBy = state.decidedBy;
    this.comment = state.comment;
    this.decidedAt = state.decidedAt;
  }

  static create(level: number, outcome: DecisionOutcome, decidedBy: string, comment: string | null, decidedAt: Date): ClaimDecision {
    return new ClaimDecision({
      id: 0,
      level,
      outcome,
      decidedBy: Guard.text(decidedBy, "Decided by", ClaimDecision.DecidedByMaxLength),
      comment: Guard.optionalText(comment, "Comment", ClaimDecision.CommentMaxLength),
      decidedAt,
    });
  }

  static restore(state: DecisionState): ClaimDecision {
    return new ClaimDecision(state);
  }
}

export interface ClaimState {
  id: number;
  version: number;
  employeeId: number;
  title: string;
  status: ClaimStatus;
  total: number;
  createdAt: Date;
  updatedAt: Date;
  submittedAt: Date | null;
  decidedAt: Date | null;
  paidAt: Date | null;
  paymentReference: string | null;
}

export class ExpenseClaim extends AggregateRoot {
  static readonly TitleMaxLength = 150;
  static readonly MaxLines = 200;
  static readonly PaymentReferenceMaxLength = 50;
  static readonly ApprovalLevel = 1;

  static readonly transitions = new StatusTransitions<ClaimStatus>("Expense claim", ClaimStatuses)
    .allow("Draft", "Submitted")
    .allow("Submitted", "Approved", "Rejected")
    .allow("Approved", "Paid");

  readonly #lines: ExpenseLine[];
  readonly #decisions: ClaimDecision[];
  #employeeId: number;
  #title: string;
  #status: ClaimStatus;
  #total: number;
  #createdAt: Date;
  #updatedAt: Date;
  #submittedAt: Date | null;
  #decidedAt: Date | null;
  #paidAt: Date | null;
  #paymentReference: string | null;

  private constructor(state: ClaimState, lines: ExpenseLine[], decisions: ClaimDecision[]) {
    super(state.id, state.version);
    this.#employeeId = state.employeeId;
    this.#title = state.title;
    this.#status = state.status;
    this.#total = state.total;
    this.#createdAt = state.createdAt;
    this.#updatedAt = state.updatedAt;
    this.#submittedAt = state.submittedAt;
    this.#decidedAt = state.decidedAt;
    this.#paidAt = state.paidAt;
    this.#paymentReference = state.paymentReference;
    this.#lines = lines;
    this.#decisions = decisions;
  }

  static create(employee: Employee, title: string, now: Date): ExpenseClaim {
    if (!employee.isActive) {
      throw new BusinessRuleError("employee_inactive", `Employee ${employee.employeeNumber} is inactive and cannot raise claims.`);
    }
    return new ExpenseClaim(
      {
        id: 0,
        version: 0,
        employeeId: employee.id,
        title: Guard.text(title, "Title", ExpenseClaim.TitleMaxLength),
        status: "Draft",
        total: 0,
        createdAt: now,
        updatedAt: now,
        submittedAt: null,
        decidedAt: null,
        paidAt: null,
        paymentReference: null,
      },
      [],
      [],
    );
  }

  static restore(state: ClaimState, lines: ExpenseLine[], decisions: ClaimDecision[]): ExpenseClaim {
    return new ExpenseClaim(state, lines, decisions);
  }

  get employeeId(): number { return this.#employeeId; }
  get title(): string { return this.#title; }
  get status(): ClaimStatus { return this.#status; }
  get total(): number { return this.#total; }
  get createdAt(): Date { return this.#createdAt; }
  get updatedAt(): Date { return this.#updatedAt; }
  get submittedAt(): Date | null { return this.#submittedAt; }
  get decidedAt(): Date | null { return this.#decidedAt; }
  get paidAt(): Date | null { return this.#paidAt; }
  get paymentReference(): string | null { return this.#paymentReference; }
  get lines(): readonly ExpenseLine[] { return this.#lines; }
  get decisions(): readonly ClaimDecision[] { return this.#decisions; }
  get isEditable(): boolean { return this.#status === "Draft"; }

  retitle(title: string, now: Date): void {
    this.#ensureEditable();
    this.#title = Guard.text(title, "Title", ExpenseClaim.TitleMaxLength);
    this.#updatedAt = now;
  }

  addLine(category: ExpenseCategory, details: LineDetails, now: Date): ExpenseLine {
    this.#ensureEditable();
    if (this.#lines.length >= ExpenseClaim.MaxLines) {
      throw new BusinessRuleError("too_many_lines", `A claim can have at most ${ExpenseClaim.MaxLines} lines.`);
    }
    const line = ExpenseLine.create(category, details);
    this.#lines.push(line);
    this.#recalculate(now);
    return line;
  }

  updateLine(lineId: number, category: ExpenseCategory, details: LineDetails, now: Date): ExpenseLine {
    this.#ensureEditable();
    const line = this.#findLine(lineId);
    line.apply(category, details);
    this.#recalculate(now);
    return line;
  }

  removeLine(lineId: number, now: Date): void {
    this.#ensureEditable();
    this.#lines.splice(this.#lines.indexOf(this.#findLine(lineId)), 1);
    this.#recalculate(now);
  }

  ensureCanBeDeleted(): void {
    if (!this.isEditable) {
      throw new BusinessRuleError("claim_not_deletable", `Claim ${this.id} is ${this.#status}; only draft claims can be deleted.`);
    }
  }

  /** Submits the claim. The policy check must have been run against the current lines. */
  submit(policyCheck: PolicyCheckResult, now: Date): void {
    ExpenseClaim.transitions.ensureCanTransition(this.#status, "Submitted");
    if (policyCheck.violations.length > 0) {
      throw new PolicyViolationError(policyCheck.violations);
    }
    this.#status = "Submitted";
    this.#submittedAt = now;
    this.#updatedAt = now;
    const { employeeId, total } = this;
    this.raise((): ClaimSubmitted => ({ type: "ClaimSubmitted", claimId: this.id, employeeId, total, occurredAt: now }));
  }

  approve(approvedBy: string, comment: string | null, now: Date): void {
    ExpenseClaim.transitions.ensureCanTransition(this.#status, "Approved");
    const decision = this.#recordDecision("Approved", approvedBy, comment, now);
    this.#status = "Approved";
    const { employeeId, total } = this;
    this.raise(
      (): ClaimApproved => ({ type: "ClaimApproved", claimId: this.id, employeeId, total, approvedBy: decision.decidedBy, occurredAt: now }),
    );
  }

  reject(rejectedBy: string, reason: string, now: Date): void {
    ExpenseClaim.transitions.ensureCanTransition(this.#status, "Rejected");
    const trimmed = Guard.text(reason, "Rejection reason", ClaimDecision.CommentMaxLength);
    const decision = this.#recordDecision("Rejected", rejectedBy, trimmed, now);
    this.#status = "Rejected";
    const { employeeId } = this;
    this.raise(
      (): ClaimRejected => ({ type: "ClaimRejected", claimId: this.id, employeeId, rejectedBy: decision.decidedBy, reason: trimmed, occurredAt: now }),
    );
  }

  markPaid(paymentReference: string | null, now: Date): void {
    ExpenseClaim.transitions.ensureCanTransition(this.#status, "Paid");
    this.#paymentReference = Guard.optionalText(paymentReference, "Payment reference", ExpenseClaim.PaymentReferenceMaxLength);
    this.#status = "Paid";
    this.#paidAt = now;
    this.#updatedAt = now;
  }

  #recordDecision(outcome: DecisionOutcome, decidedBy: string, comment: string | null, now: Date): ClaimDecision {
    const decision = ClaimDecision.create(ExpenseClaim.ApprovalLevel, outcome, decidedBy, comment, now);
    this.#decisions.push(decision);
    this.#decidedAt = now;
    this.#updatedAt = now;
    return decision;
  }

  #ensureEditable(): void {
    if (!this.isEditable) {
      throw new BusinessRuleError("claim_not_editable", `Claim ${this.id} is ${this.#status} and can no longer be changed.`);
    }
  }

  #findLine(lineId: number): ExpenseLine {
    const line = this.#lines.find((l) => l.id === lineId);
    if (!line) {
      throw new NotFoundError("Expense line", lineId);
    }
    return line;
  }

  #recalculate(now: Date): void {
    this.#total = sumBy(this.#lines, (line) => line.amount);
    this.#updatedAt = now;
  }
}
