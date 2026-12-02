import { describe, expect, it } from "vitest";
import { ExpenseCategory, ExpensePolicy } from "../../../src/domain/categories/expense-category.js";
import { BusinessRuleError } from "../../../src/domain/common/errors.js";
import { Employee } from "../../../src/domain/employees/employee.js";
import { caught, employee, mileageCategory, policy, standardCategory } from "../support/builders.js";

describe("Employee", () => {
  it("is active with normalised values when created", () => {
    const created = Employee.create(" e-001 ", " Employee 001 ", "USER1@Example.com", " Department A ");
    expect([created.employeeNumber, created.displayName, created.email, created.department, created.isActive]).toEqual([
      "E-001",
      "Employee 001",
      "user1@example.com",
      "Department A",
      true,
    ]);
    expect(created.isNew).toBe(true);
  });

  it("rejects an employee number longer than the maximum", () => {
    const error = caught(() => Employee.create("E".repeat(21), "Employee", "user1@example.com", "Department A"));
    expect([error.code, error.message]).toEqual(["too_long", "Employee number must be at most 20 characters."]);
  });

  it("replaces the name, email and department", () => {
    const e = employee();
    e.updateDetails("Employee 002", "User2@Example.com", "Department B");
    expect([e.displayName, e.email, e.department]).toEqual(["Employee 002", "user2@example.com", "Department B"]);
  });

  it("checks every value before changing any of them", () => {
    const e = employee();
    const error = caught(() => e.updateDetails("Employee 002", "user2@example.com", " "));
    expect(error.message).toBe("Department is required.");
    expect([e.displayName, e.email]).toEqual(["Employee 001", "user1@example.com"]);
  });

  it("round-trips deactivate and activate", () => {
    const e = employee();
    e.deactivate();
    expect(e.isActive).toBe(false);
    e.activate();
    expect(e.isActive).toBe(true);
  });

  it("refuses to deactivate twice", () => {
    const e = employee({ active: false });
    const error = caught(() => e.deactivate());
    expect(error).toBeInstanceOf(BusinessRuleError);
    expect([error.code, error.message]).toEqual(["employee_already_inactive", "Employee E001 is already inactive."]);
  });

  it("refuses to activate an active employee", () => {
    expect(caught(() => employee().activate()).code).toBe("employee_already_active");
  });
});

describe("ExpenseCategory", () => {
  it("is active with an upper-case code when created", () => {
    const category = ExpenseCategory.create(" meals ", " Meals ", "Standard", policy({ maxPerLine: 60 }));
    expect([category.code, category.name, category.kind, category.isActive, category.policy.maxPerLine]).toEqual(["MEALS", "Meals", "Standard", true, 60]);
  });

  it("refuses a policy that does not fit its kind", () => {
    expect(caught(() => ExpenseCategory.create("CAR", "Car", "Mileage", policy())).code).toBe("invalid_policy");
    expect(caught(() => ExpenseCategory.create("CAR", "Car", "Standard", policy({ mileageRatePerKm: 0.3 }))).code).toBe("invalid_policy");
  });

  it("renames without touching anything else", () => {
    const category = standardCategory({ maxPerLine: 60 });
    category.rename(" Food ");
    expect([category.name, category.code, category.policy.maxPerLine]).toEqual(["Food", "MEALS", 60]);
  });

  it("replaces the limits when the policy changes", () => {
    const category = standardCategory({ maxPerLine: 60 });
    category.changePolicy(policy({ maxPerLine: 80, dailyLimit: 150, receiptRequiredAbove: 10 }));
    expect(category.policy.toSettings()).toEqual({ maxPerLine: 80, dailyLimit: 150, receiptRequiredAbove: 10, mileageRatePerKm: null });
  });

  it("keeps the kind rules when the policy changes", () => {
    const category = mileageCategory(0.45);
    expect(caught(() => category.changePolicy(policy())).message).toBe("A mileage category needs a mileage rate greater than zero.");
    expect(category.policy.mileageRatePerKm).toBe(0.45);
  });

  it("works out a mileage amount rounded to cents", () => {
    expect(mileageCategory(0.45).calculateMileageAmount(35.5)).toBe(15.98);
    expect(mileageCategory(0.3333).calculateMileageAmount(10)).toBe(3.33);
  });

  it("cannot work out a mileage amount for a standard category", () => {
    const error = caught(() => standardCategory().calculateMileageAmount(10));
    expect([error.code, error.message]).toEqual(["not_mileage_category", "Category MEALS is not a mileage category."]);
  });

  it("changes the flag on deactivate and activate, refusing repeats", () => {
    const category = standardCategory();
    category.deactivate();
    expect(category.isActive).toBe(false);
    expect(caught(() => category.deactivate()).code).toBe("category_already_inactive");
    category.activate();
    expect(category.isActive).toBe(true);
    expect(caught(() => category.activate()).code).toBe("category_already_active");
  });
});

describe("ExpensePolicy", () => {
  const create = (settings: Parameters<typeof policy>[0], kind: "Standard" | "Mileage" = "Standard") => ExpensePolicy.create(kind, policy(settings));
  const failure = (settings: Parameters<typeof policy>[0], kind: "Standard" | "Mileage" = "Standard") => caught(() => create(settings, kind));

  it("allows everything without limits", () => {
    const p = create({});
    expect(p.exceedsMaxPerLine(1_000_000)).toBe(false);
    expect(p.isReceiptRequired(1_000_000)).toBe(false);
  });

  it.each([
    [{ maxPerLine: 0 }, "Maximum per line must be greater than zero."],
    [{ maxPerLine: -5 }, "Maximum per line must be greater than zero."],
    [{ dailyLimit: 0 }, "Daily limit must be greater than zero."],
    [{ maxPerLine: 10.555 }, "Maximum per line can have at most 2 decimals."],
    [{ dailyLimit: 0.001 }, "Daily limit can have at most 2 decimals."],
    [{ receiptRequiredAbove: 12.345 }, "The receipt threshold can have at most 2 decimals."],
  ])("rejects %j", (settings, message) => {
    const error = failure(settings);
    expect([error.code, error.message]).toEqual(["invalid_policy", message]);
  });

  it("does not allow a negative receipt threshold", () => {
    expect(failure({ receiptRequiredAbove: -1 }).message).toBe("The receipt threshold cannot be negative.");
  });

  it("requires a receipt for every amount with a threshold of zero", () => {
    const p = create({ receiptRequiredAbove: 0 });
    expect(p.isReceiptRequired(0.01)).toBe(true);
  });

  it("requires a receipt only above the threshold", () => {
    const p = create({ receiptRequiredAbove: 25 });
    expect([p.isReceiptRequired(25), p.isReceiptRequired(25.01)]).toEqual([false, true]);
  });

  it("exceeds the maximum only above it", () => {
    const p = create({ maxPerLine: 60 });
    expect([p.exceedsMaxPerLine(60), p.exceedsMaxPerLine(60.01)]).toEqual([false, true]);
  });

  it("does not allow the maximum per line above the daily limit", () => {
    expect(failure({ maxPerLine: 200, dailyLimit: 100 }).message).toBe("The maximum per line cannot be higher than the daily limit.");
  });

  it("allows the maximum per line to equal the daily limit", () => {
    expect(create({ maxPerLine: 100, dailyLimit: 100 }).maxPerLine).toBe(100);
  });

  it("needs a rate for mileage", () => {
    expect(failure({}, "Mileage").message).toBe("A mileage category needs a mileage rate greater than zero.");
    expect(failure({ mileageRatePerKm: 0 }, "Mileage").message).toBe("A mileage category needs a mileage rate greater than zero.");
  });

  it("allows four decimals in a mileage rate but not five", () => {
    expect(create({ mileageRatePerKm: 0.4512 }, "Mileage").mileageRatePerKm).toBe(0.4512);
    expect(failure({ mileageRatePerKm: 0.45123 }, "Mileage").message).toBe("The mileage rate can have at most 4 decimals.");
  });

  it("does not allow a mileage rate on a standard policy", () => {
    expect(failure({ mileageRatePerKm: 0.45 }).message).toBe("Only mileage categories can have a mileage rate.");
  });

  it("returns the settings it was created from", () => {
    const settings = policy({ maxPerLine: 60, dailyLimit: 100, receiptRequiredAbove: 25 });
    expect(ExpensePolicy.create("Standard", settings).toSettings()).toEqual(settings);
  });
});
