import type { ExpenseCategory } from "../categories/expense-category.js";
import type { DateOnly } from "../common/dates.js";
import { Entity } from "../common/entity.js";
import { BusinessRuleError } from "../common/errors.js";
import { Guard } from "../common/guard.js";
import { Money } from "../common/money.js";

/** What the employee enters for one line: an amount for standard categories, a distance for mileage. */
export interface LineDetails {
  expenseDate: DateOnly;
  description: string;
  amount: number | null;
  distanceKm: number | null;
  hasReceipt: boolean;
}

export interface LineState {
  id: number;
  categoryId: number;
  expenseDate: DateOnly;
  description: string;
  amount: number;
  distanceKm: number | null;
  mileageRatePerKm: number | null;
  hasReceipt: boolean;
}

interface Priced {
  amount: number;
  distanceKm: number | null;
  mileageRatePerKm: number | null;
}

export class ExpenseLine extends Entity {
  static readonly DescriptionMaxLength = 200;
  static readonly MaxDistanceKm = 5000;

  #categoryId: number;
  #expenseDate: DateOnly;
  #description: string;
  #amount: number;
  #distanceKm: number | null;
  /** The rate the amount was worked out with, kept so a later rate change does not alter the line. */
  #mileageRatePerKm: number | null;
  #hasReceipt: boolean;

  private constructor(state: LineState) {
    super(state.id);
    this.#categoryId = state.categoryId;
    this.#expenseDate = state.expenseDate;
    this.#description = state.description;
    this.#amount = state.amount;
    this.#distanceKm = state.distanceKm;
    this.#mileageRatePerKm = state.mileageRatePerKm;
    this.#hasReceipt = state.hasReceipt;
  }

  static create(category: ExpenseCategory, details: LineDetails): ExpenseLine {
    const line = new ExpenseLine({
      id: 0,
      categoryId: 0,
      expenseDate: details.expenseDate,
      description: "",
      amount: 0,
      distanceKm: null,
      mileageRatePerKm: null,
      hasReceipt: false,
    });
    line.apply(category, details);
    return line;
  }

  static restore(state: LineState): ExpenseLine {
    return new ExpenseLine(state);
  }

  get categoryId(): number { return this.#categoryId; }
  get expenseDate(): DateOnly { return this.#expenseDate; }
  get description(): string { return this.#description; }
  get amount(): number { return this.#amount; }
  get distanceKm(): number | null { return this.#distanceKm; }
  get mileageRatePerKm(): number | null { return this.#mileageRatePerKm; }
  get hasReceipt(): boolean { return this.#hasReceipt; }

  /** Replaces the line's values. Everything is checked first, so a failed change leaves the line as it was. */
  apply(category: ExpenseCategory, details: LineDetails): void {
    if (!category.isActive) {
      throw new BusinessRuleError("category_inactive", `Category ${category.code} is inactive and cannot be used.`);
    }
    const description = Guard.text(details.description, "Description", ExpenseLine.DescriptionMaxLength);
    const priced = category.kind === "Mileage" ? ExpenseLine.#mileage(category, details) : ExpenseLine.#standard(details);
    this.#categoryId = category.id;
    this.#expenseDate = details.expenseDate;
    this.#description = description;
    this.#amount = priced.amount;
    this.#distanceKm = priced.distanceKm;
    this.#mileageRatePerKm = priced.mileageRatePerKm;
    this.#hasReceipt = details.hasReceipt;
  }

  static #mileage(category: ExpenseCategory, details: LineDetails): Priced {
    if (details.amount !== null) {
      throw new BusinessRuleError("mileage_amount_not_allowed", "Mileage lines take a distance; the amount is calculated.");
    }
    const distance = details.distanceKm;
    if (distance === null || distance <= 0) {
      throw new BusinessRuleError("distance_required", "Mileage lines need a distance greater than zero.");
    }
    if (distance > ExpenseLine.MaxDistanceKm) {
      throw new BusinessRuleError("distance_too_large", `A single mileage line cannot exceed ${ExpenseLine.MaxDistanceKm} km.`);
    }
    if (!Money.hasValidScale(distance)) {
      throw new BusinessRuleError("invalid_distance", `Distance can have at most ${Money.decimals} decimals.`);
    }
    return {
      amount: category.calculateMileageAmount(distance),
      distanceKm: distance,
      mileageRatePerKm: category.policy.mileageRatePerKm,
    };
  }

  static #standard(details: LineDetails): Priced {
    if (details.distanceKm !== null) {
      throw new BusinessRuleError("distance_not_allowed", "Only mileage lines take a distance.");
    }
    if (details.amount === null) {
      throw new BusinessRuleError("amount_required", "Amount is required.");
    }
    return { amount: Money.requirePositive(details.amount, "Amount"), distanceKm: null, mileageRatePerKm: null };
  }
}
