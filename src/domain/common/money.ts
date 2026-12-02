import { BusinessRuleError } from "./errors.js";
import { hasAtMostDecimals, round } from "./numbers.js";

export const Money = {
  decimals: 2,

  round(value: number): number {
    return round(value, Money.decimals);
  },

  hasValidScale(value: number): boolean {
    return hasAtMostDecimals(value, Money.decimals);
  },

  /** Two decimals with a dot and no thousands separator, whatever the locale: 1234.50. */
  format(value: number): string {
    return round(value, Money.decimals).toFixed(Money.decimals);
  },

  requirePositive(value: number, field: string): number {
    if (!(value > 0)) {
      throw new BusinessRuleError("invalid_amount", `${field} must be greater than zero.`);
    }
    if (!Money.hasValidScale(value)) {
      throw new BusinessRuleError("invalid_amount", `${field} can have at most ${Money.decimals} decimals.`);
    }
    return value;
  },
};
