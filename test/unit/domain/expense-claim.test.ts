import { describe, expect, it } from "vitest";
import { ExpenseClaim, type ClaimApproved, type ClaimRejected, type ClaimSubmitted } from "../../../src/domain/claims/expense-claim.js";
import { InvalidStatusTransitionError, NotFoundError } from "../../../src/domain/common/errors.js";
import { PolicyViolationError, type PolicyViolation } from "../../../src/domain/policies/policy-evaluator.js";
import {
  amountLine,
  assignLineIds,
  caught,
  distanceLine,
  draftClaim,
  employee,
  mileageCategory,
  Now,
  passed,
  standardCategory,
} from "../support/builders.js";

const later = new Date("2026-03-16T12:00:00Z");

function violation(code: string): PolicyViolation {
  return { code, message: code, lineIds: [], categoryId: null, expenseDate: null, amount: null, limit: null };
}

function submitted(): ExpenseClaim {
  const claim = draftClaim();
  claim.addLine(standardCategory(), amountLine(20), Now);
  assignLineIds(claim);
  claim.submit(passed, Now);
  claim.clearEvents();
  return claim;
}

function approved(): ExpenseClaim {
  const claim = submitted();
  claim.approve("approver1", null, Now);
  claim.clearEvents();
  return claim;
}

describe("ExpenseClaim", () => {
  it("starts as a draft owned by the employee", () => {
    const claim = ExpenseClaim.create(employee({ id: 7 }), "  Site visit ", Now);
    expect([claim.employeeId, claim.title, claim.status, claim.total, claim.createdAt, claim.updatedAt]).toEqual([7, "Site visit", "Draft", 0, Now, Now]);
    expect([claim.submittedAt, claim.decidedAt, claim.paidAt, claim.paymentReference]).toEqual([null, null, null, null]);
    expect(claim.isEditable).toBe(true);
  });

  it("cannot be raised by an inactive employee", () => {
    const error = caught(() => ExpenseClaim.create(employee({ active: false }), "Trip", Now));
    expect([error.code, error.message]).toEqual(["employee_inactive", "Employee E001 is inactive and cannot raise claims."]);
  });

  it("has a maximum title length", () => {
    expect(caught(() => ExpenseClaim.create(employee(), "x".repeat(151), Now)).message).toBe("Title must be at most 150 characters.");
    expect(ExpenseClaim.create(employee(), "x".repeat(150), Now).title).toHaveLength(150);
  });

  it("updates the total and the change time when lines are added", () => {
    const claim = draftClaim();
    claim.addLine(standardCategory(), amountLine(10.1), Now);
    claim.addLine(standardCategory(), amountLine(0.2), later);
    expect(claim.total).toBe(10.3);
    expect(claim.updatedAt).toEqual(later);
    expect(claim.lines).toHaveLength(2);
  });

  it("works out mileage lines and mixes them with standard lines", () => {
    const claim = draftClaim();
    claim.addLine(standardCategory(), amountLine(10), Now);
    const trip = claim.addLine(mileageCategory(0.45), distanceLine(35.5), Now);
    expect(trip.amount).toBe(15.98);
    expect(claim.total).toBe(25.98);
  });

  it("does not take lines once submitted", () => {
    const claim = submitted();
    const error = caught(() => claim.addLine(standardCategory(), amountLine(5), Now));
    expect([error.code, error.message]).toEqual(["claim_not_editable", "Claim 12 is Submitted and can no longer be changed."]);
  });

  it("has a maximum number of lines", () => {
    const claim = draftClaim();
    for (let i = 0; i < ExpenseClaim.MaxLines; i++) {
      claim.addLine(standardCategory(), amountLine(1), Now);
    }
    const error = caught(() => claim.addLine(standardCategory(), amountLine(1), Now));
    expect([error.code, error.message]).toEqual(["too_many_lines", "A claim can have at most 200 lines."]);
    expect(claim.total).toBe(200);
  });

  it("changes a line's values and the total on update", () => {
    const claim = draftClaim();
    claim.addLine(standardCategory(), amountLine(10), Now);
    claim.addLine(standardCategory(), amountLine(5), Now);
    assignLineIds(claim);
    const line = claim.updateLine(1, standardCategory(), amountLine(31, { description: "Taxi", hasReceipt: false }), later);
    expect([line.amount, line.description, line.hasReceipt]).toEqual([31, "Taxi", false]);
    expect(claim.total).toBe(36);
    expect(claim.updatedAt).toEqual(later);
  });

  it("lets a line switch from standard to mileage", () => {
    const claim = draftClaim();
    claim.addLine(standardCategory(), amountLine(10), Now);
    assignLineIds(claim);
    const line = claim.updateLine(1, mileageCategory(0.5), distanceLine(20), Now);
    expect([line.categoryId, line.amount, line.distanceKm, line.mileageRatePerKm]).toEqual([4, 10, 20, 0.5]);
  });

  it("does not find an unknown line to update", () => {
    const claim = draftClaim();
    const error = caught(() => claim.updateLine(99, standardCategory(), amountLine(5), Now));
    expect(error).toBeInstanceOf(NotFoundError);
    expect(error.message).toBe("Expense line 99 was not found.");
  });

  it("works out the total again when a line is removed", () => {
    const claim = draftClaim();
    claim.addLine(standardCategory(), amountLine(10), Now);
    claim.addLine(standardCategory(), amountLine(5), Now);
    assignLineIds(claim);
    claim.removeLine(2, later);
    expect(claim.total).toBe(10);
    expect(claim.lines.map((l) => l.id)).toEqual([1]);
  });

  it("does not find an unknown line to remove", () => {
    expect(caught(() => draftClaim().removeLine(5, Now))).toBeInstanceOf(NotFoundError);
  });

  it("retitles a draft", () => {
    const claim = draftClaim();
    claim.retitle(" Conference ", later);
    expect([claim.title, claim.updatedAt]).toEqual(["Conference", later]);
  });

  it("does not retitle after submission", () => {
    expect(caught(() => submitted().retitle("New", Now)).code).toBe("claim_not_editable");
  });

  it("moves to submitted and raises an event when there are no violations", () => {
    const claim = draftClaim();
    claim.addLine(standardCategory(), amountLine(33), Now);
    claim.submit(passed, later);
    expect([claim.status, claim.submittedAt, claim.updatedAt]).toEqual(["Submitted", later, later]);
    expect(claim.dequeueEvents()).toEqual([
      { type: "ClaimSubmitted", claimId: 12, employeeId: 7, total: 33, occurredAt: later } satisfies ClaimSubmitted,
    ]);
  });

  it("stays a draft when submitted with violations", () => {
    const claim = draftClaim();
    const error = caught(() => claim.submit({ violations: [violation("empty_claim")] }, Now));
    expect(error).toBeInstanceOf(PolicyViolationError);
    expect(error.violations.map((v: PolicyViolation) => v.code)).toEqual(["empty_claim"]);
    expect(claim.status).toBe("Draft");
    expect(claim.hasEvents).toBe(false);
  });

  it("counts the violations in the message", () => {
    expect(new PolicyViolationError([violation("a")]).message).toBe("The claim breaks expense policy (1 violation).");
    expect(new PolicyViolationError([violation("a"), violation("b")]).message).toBe("The claim breaks expense policy (2 violations).");
    expect(new PolicyViolationError([violation("a")]).extensions).toEqual({ violations: [violation("a")] });
  });

  it("cannot be submitted again", () => {
    const error = caught(() => submitted().submit(passed, Now));
    expect(error).toBeInstanceOf(InvalidStatusTransitionError);
    expect(error.message).toBe("Expense claim cannot move from Submitted to Submitted.");
  });

  it("checks the transition before the violations", () => {
    expect(caught(() => submitted().submit({ violations: [violation("x")] }, Now))).toBeInstanceOf(InvalidStatusTransitionError);
  });

  it("records a decision and raises an event on approval", () => {
    const claim = submitted();
    claim.approve(" approver1 ", " Fine ", later);
    expect([claim.status, claim.decidedAt, claim.updatedAt]).toEqual(["Approved", later, later]);
    const decision = claim.decisions[0];
    expect([decision?.level, decision?.outcome, decision?.decidedBy, decision?.comment, decision?.decidedAt]).toEqual([1, "Approved", "approver1", "Fine", later]);
    expect(claim.dequeueEvents()).toEqual([
      { type: "ClaimApproved", claimId: 12, employeeId: 7, total: 20, approvedBy: "approver1", occurredAt: later } satisfies ClaimApproved,
    ]);
  });

  it("stores no comment when approved without one", () => {
    const claim = submitted();
    claim.approve("approver1", "  ", Now);
    expect(claim.decisions[0]?.comment).toBeNull();
  });

  it("has a maximum approval comment length", () => {
    const claim = submitted();
    expect(caught(() => claim.approve("approver1", "x".repeat(501), Now)).message).toBe("Comment must be at most 500 characters.");
    expect(claim.status).toBe("Submitted");
    expect(claim.decisions).toHaveLength(0);
  });

  it("cannot approve a draft", () => {
    expect(caught(() => draftClaim().approve("approver1", null, Now)).message).toBe("Expense claim cannot move from Draft to Approved.");
  });

  it("records the reason and raises an event on rejection", () => {
    const claim = submitted();
    claim.reject("approver2", " Duplicate ", later);
    expect(claim.status).toBe("Rejected");
    expect(claim.decisions.map((d) => [d.outcome, d.comment])).toEqual([["Rejected", "Duplicate"]]);
    expect(claim.dequeueEvents()).toEqual([
      { type: "ClaimRejected", claimId: 12, employeeId: 7, rejectedBy: "approver2", reason: "Duplicate", occurredAt: later } satisfies ClaimRejected,
    ]);
  });

  it("needs a reason to reject", () => {
    const claim = submitted();
    expect(caught(() => claim.reject("approver2", " ", Now)).message).toBe("Rejection reason is required.");
    expect(claim.status).toBe("Submitted");
  });

  it("cannot reject an approved claim", () => {
    expect(caught(() => approved().reject("approver2", "Late", Now))).toBeInstanceOf(InvalidStatusTransitionError);
  });

  it("stores the payment reference and time when paid", () => {
    const claim = approved();
    claim.markPaid(" PAY-0001 ", later);
    expect([claim.status, claim.paymentReference, claim.paidAt, claim.updatedAt]).toEqual(["Paid", "PAY-0001", later, later]);
    expect(claim.hasEvents).toBe(false);
  });

  it("can be paid without a reference", () => {
    const claim = approved();
    claim.markPaid(null, Now);
    expect([claim.status, claim.paymentReference]).toEqual(["Paid", null]);
  });

  it("has a maximum payment reference length", () => {
    const claim = approved();
    expect(caught(() => claim.markPaid("x".repeat(51), Now)).message).toBe("Payment reference must be at most 50 characters.");
    expect(claim.status).toBe("Approved");
  });

  it.each([
    ["submitted", submitted],
    ["draft", () => draftClaim()],
  ])("cannot pay a %s claim", (_name, build) => {
    expect(caught(() => build().markPaid(null, Now))).toBeInstanceOf(InvalidStatusTransitionError);
  });

  it("cannot pay a rejected claim", () => {
    const claim = submitted();
    claim.reject("approver2", "No", Now);
    expect(caught(() => claim.markPaid(null, Now)).message).toBe("Expense claim cannot move from Rejected to Paid.");
  });

  it("cannot pay a paid claim again", () => {
    const claim = approved();
    claim.markPaid(null, Now);
    expect(caught(() => claim.markPaid(null, Now)).message).toBe("Expense claim cannot move from Paid to Paid.");
  });

  it("can only be deleted as a draft", () => {
    expect(() => draftClaim().ensureCanBeDeleted()).not.toThrow();
    const error = caught(() => approved().ensureCanBeDeleted());
    expect([error.code, error.message]).toEqual(["claim_not_deletable", "Claim 12 is Approved; only draft claims can be deleted."]);
  });

  it("lists the allowed transitions in status order", () => {
    expect(ExpenseClaim.transitions.allowedFrom("Draft")).toEqual(["Submitted"]);
    expect(ExpenseClaim.transitions.allowedFrom("Submitted")).toEqual(["Approved", "Rejected"]);
    expect(ExpenseClaim.transitions.allowedFrom("Paid")).toEqual([]);
  });

  it("empties the events when they are cleared", () => {
    const claim = draftClaim();
    claim.addLine(standardCategory(), amountLine(5), Now);
    claim.submit(passed, Now);
    expect(claim.hasEvents).toBe(true);
    claim.clearEvents();
    expect(claim.dequeueEvents()).toEqual([]);
  });
});
