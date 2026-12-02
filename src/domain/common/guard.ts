import { BusinessRuleError } from "./errors.js";

export const Guard = {
  text(value: string | null | undefined, field: string, maxLength: number): string {
    const trimmed = value?.trim() ?? "";
    if (trimmed.length === 0) {
      throw new BusinessRuleError("required", `${field} is required.`);
    }
    if (trimmed.length > maxLength) {
      throw new BusinessRuleError("too_long", `${field} must be at most ${maxLength} characters.`);
    }
    return trimmed;
  },

  optionalText(value: string | null | undefined, field: string, maxLength: number): string | null {
    return value === null || value === undefined || value.trim().length === 0 ? null : Guard.text(value, field, maxLength);
  },
};
