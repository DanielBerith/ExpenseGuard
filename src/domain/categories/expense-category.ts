import { AggregateRoot } from "../common/entity.js";
import { BusinessRuleError } from "../common/errors.js";
import { Guard } from "../common/guard.js";
import { Money } from "../common/money.js";
import { hasAtMostDecimals } from "../common/numbers.js";

/** Standard: the employee enters the amount. Mileage: the employee enters a distance and the amount is worked out. */
export const CategoryKinds = ["Standard", "Mileage"] as const;
export type CategoryKind = (typeof CategoryKinds)[number];

/** Policy values as entered, before they are checked against the category kind. Null means no limit. */
export interface PolicySettings {
  maxPerLine: number | null;
  dailyLimit: number | null;
  receiptRequiredAbove: number | null;
  mileageRatePerKm: number | null;
}

function invalid(message: string): BusinessRuleError {
  return new BusinessRuleError("invalid_policy", message);
}

function requirePositiveMoney(value: number | null, name: string): void {
  if (value === null) {
    return;
  }
  if (value <= 0) {
    throw invalid(`${name} must be greater than zero.`);
  }
  if (!Money.hasValidScale(value)) {
    throw invalid(`${name} can have at most ${Money.decimals} decimals.`);
  }
}

/** The spending rules of an expense category. */
export class ExpensePolicy {
  static readonly MileageRateDecimals = 4;

  readonly maxPerLine: number | null;
  readonly dailyLimit: number | null;
  readonly receiptRequiredAbove: number | null;
  readonly mileageRatePerKm: number | null;

  private constructor(settings: PolicySettings) {
    this.maxPerLine = settings.maxPerLine;
    this.dailyLimit = settings.dailyLimit;
    this.receiptRequiredAbove = settings.receiptRequiredAbove;
    this.mileageRatePerKm = settings.mileageRatePerKm;
  }

  static create(kind: CategoryKind, settings: PolicySettings): ExpensePolicy {
    requirePositiveMoney(settings.maxPerLine, "Maximum per line");
    requirePositiveMoney(settings.dailyLimit, "Daily limit");
    const threshold = settings.receiptRequiredAbove;
    if (threshold !== null) {
      if (threshold < 0) {
        throw invalid("The receipt threshold cannot be negative.");
      }
      if (!Money.hasValidScale(threshold)) {
        throw invalid(`The receipt threshold can have at most ${Money.decimals} decimals.`);
      }
    }
    if (settings.maxPerLine !== null && settings.dailyLimit !== null && settings.maxPerLine > settings.dailyLimit) {
      throw invalid("The maximum per line cannot be higher than the daily limit.");
    }
    const rate = settings.mileageRatePerKm;
    if (kind === "Mileage") {
      if (rate === null || rate <= 0) {
        throw invalid("A mileage category needs a mileage rate greater than zero.");
      }
      if (!hasAtMostDecimals(rate, ExpensePolicy.MileageRateDecimals)) {
        throw invalid(`The mileage rate can have at most ${ExpensePolicy.MileageRateDecimals} decimals.`);
      }
    } else if (rate !== null) {
      throw invalid("Only mileage categories can have a mileage rate.");
    }
    return new ExpensePolicy(settings);
  }

  static restore(settings: PolicySettings): ExpensePolicy {
    return new ExpensePolicy(settings);
  }

  exceedsMaxPerLine(amount: number): boolean {
    return this.maxPerLine !== null && amount > this.maxPerLine;
  }

  isReceiptRequired(amount: number): boolean {
    return this.receiptRequiredAbove !== null && amount > this.receiptRequiredAbove;
  }

  toSettings(): PolicySettings {
    return {
      maxPerLine: this.maxPerLine,
      dailyLimit: this.dailyLimit,
      receiptRequiredAbove: this.receiptRequiredAbove,
      mileageRatePerKm: this.mileageRatePerKm,
    };
  }
}

export interface CategoryState {
  id: number;
  version: number;
  code: string;
  name: string;
  kind: CategoryKind;
  policy: PolicySettings;
  isActive: boolean;
}

export class ExpenseCategory extends AggregateRoot {
  static readonly CodeMaxLength = 20;
  static readonly NameMaxLength = 100;

  #code: string;
  #name: string;
  #kind: CategoryKind;
  #policy: ExpensePolicy;
  #isActive: boolean;

  private constructor(state: CategoryState, policy: ExpensePolicy) {
    super(state.id, state.version);
    this.#code = state.code;
    this.#name = state.name;
    this.#kind = state.kind;
    this.#policy = policy;
    this.#isActive = state.isActive;
  }

  static create(code: string, name: string, kind: CategoryKind, policy: PolicySettings): ExpenseCategory {
    return new ExpenseCategory(
      {
        id: 0,
        version: 0,
        code: Guard.text(code, "Code", ExpenseCategory.CodeMaxLength).toUpperCase(),
        name: Guard.text(name, "Name", ExpenseCategory.NameMaxLength),
        kind,
        policy,
        isActive: true,
      },
      ExpensePolicy.create(kind, policy),
    );
  }

  static restore(state: CategoryState): ExpenseCategory {
    return new ExpenseCategory(state, ExpensePolicy.restore(state.policy));
  }

  get code(): string { return this.#code; }
  get name(): string { return this.#name; }
  get kind(): CategoryKind { return this.#kind; }
  get policy(): ExpensePolicy { return this.#policy; }
  get isActive(): boolean { return this.#isActive; }

  rename(name: string): void {
    this.#name = Guard.text(name, "Name", ExpenseCategory.NameMaxLength);
  }

  changePolicy(settings: PolicySettings): void {
    this.#policy = ExpensePolicy.create(this.#kind, settings);
  }

  calculateMileageAmount(distanceKm: number): number {
    const rate = this.#policy.mileageRatePerKm;
    if (this.#kind !== "Mileage" || rate === null) {
      throw new BusinessRuleError("not_mileage_category", `Category ${this.#code} is not a mileage category.`);
    }
    return Money.round(distanceKm * rate);
  }

  deactivate(): void {
    if (!this.#isActive) {
      throw new BusinessRuleError("category_already_inactive", `Category ${this.#code} is already inactive.`);
    }
    this.#isActive = false;
  }

  activate(): void {
    if (this.#isActive) {
      throw new BusinessRuleError("category_already_active", `Category ${this.#code} is already active.`);
    }
    this.#isActive = true;
  }
}
