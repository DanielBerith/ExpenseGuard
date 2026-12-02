import { z } from "zod";
import { CategoryKinds, ExpenseCategory, ExpensePolicy, type CategoryKind, type PolicySettings } from "../../domain/categories/expense-category.js";
import { Money } from "../../domain/common/money.js";
import { ConflictError } from "../common/errors.js";
import { mapPage, type Paged } from "../common/paging.js";
import { object, oneOf, optionalNumber, pagingShape, parse, query, text } from "../common/validation.js";
import { found, type AppUnitOfWork } from "../repositories.js";

export const MaxAmount = 1_000_000;
export const MaxMileageRate = 100;

export interface PolicyDto {
  maxPerLine: number | null;
  dailyLimit: number | null;
  receiptRequiredAbove: number | null;
  mileageRatePerKm: number | null;
}

export interface CategoryDto {
  id: number;
  code: string;
  name: string;
  kind: CategoryKind;
  policy: PolicyDto;
  isActive: boolean;
}

export function toCategoryDto(category: ExpenseCategory): CategoryDto {
  return {
    id: category.id,
    code: category.code,
    name: category.name,
    kind: category.kind,
    policy: category.policy.toSettings(),
    isActive: category.isActive,
  };
}

const policyShape = {
  maxPerLine: optionalNumber({ min: 0, max: MaxAmount, decimals: Money.decimals }),
  dailyLimit: optionalNumber({ min: 0, max: MaxAmount, decimals: Money.decimals }),
  receiptRequiredAbove: optionalNumber({ min: 0, minInclusive: true, max: MaxAmount, decimals: Money.decimals }),
  mileageRatePerKm: optionalNumber({ min: 0, max: MaxMileageRate, decimals: ExpensePolicy.MileageRateDecimals }),
};

const categoryCode = z
  .string({ error: (issue) => (issue.input === undefined || issue.input === null ? "Required." : "Must be text.") })
  .trim()
  .superRefine((value, ctx) => {
    const message =
      value.length === 0
        ? "Required."
        : value.length > ExpenseCategory.CodeMaxLength
          ? `Must be at most ${ExpenseCategory.CodeMaxLength} characters.`
          : /^[A-Za-z0-9_-]{2,}$/.test(value)
            ? undefined
            : "Must be 2 or more letters, digits, dashes or underscores.";
    if (message) {
      ctx.addIssue({ code: "custom", message });
    }
  });

export const createCategoryRequest = object({
  code: categoryCode,
  name: text(ExpenseCategory.NameMaxLength),
  kind: oneOf(CategoryKinds),
  ...policyShape,
});
export const updateCategoryRequest = object({ name: text(ExpenseCategory.NameMaxLength), ...policyShape });
export const categoryQuery = z.object({
  search: query.text(100),
  kind: query.oneOf(CategoryKinds),
  isActive: query.boolean(),
  ...pagingShape,
});

function policyOf(request: z.output<typeof updateCategoryRequest>): PolicySettings {
  return {
    maxPerLine: request.maxPerLine,
    dailyLimit: request.dailyLimit,
    receiptRequiredAbove: request.receiptRequiredAbove,
    mileageRatePerKm: request.mileageRatePerKm,
  };
}

const entityName = "Category";

export class CategoryService {
  readonly #uow: AppUnitOfWork;

  constructor(uow: AppUnitOfWork) {
    this.#uow = uow;
  }

  list(input: unknown): Paged<CategoryDto> {
    const filter = parse(categoryQuery, input);
    return this.#uow.read((tx) => mapPage(tx.categories.list(filter), toCategoryDto));
  }

  get(id: number): CategoryDto {
    return this.#uow.read((tx) => toCategoryDto(found(tx.categories.get(id), entityName, id)));
  }

  create(actor: string, input: unknown): Promise<CategoryDto> {
    const request = parse(createCategoryRequest, input);
    return this.#uow.write(actor, (tx) => {
      const category = ExpenseCategory.create(request.code, request.name, request.kind, policyOf(request));
      if (tx.categories.codeTaken(category.code)) {
        throw new ConflictError(`Category code ${category.code} is already in use.`);
      }
      tx.categories.add(category);
      tx.save();
      return toCategoryDto(category);
    });
  }

  update(actor: string, id: number, input: unknown): Promise<CategoryDto> {
    const request = parse(updateCategoryRequest, input);
    return this.#change(actor, id, (category) => {
      category.rename(request.name);
      category.changePolicy(policyOf(request));
    });
  }

  deactivate(actor: string, id: number): Promise<CategoryDto> {
    return this.#change(actor, id, (category) => category.deactivate());
  }

  activate(actor: string, id: number): Promise<CategoryDto> {
    return this.#change(actor, id, (category) => category.activate());
  }

  #change(actor: string, id: number, change: (category: ExpenseCategory) => void): Promise<CategoryDto> {
    return this.#uow.write(actor, (tx) => {
      const category = found(tx.categories.get(id), entityName, id);
      change(category);
      return toCategoryDto(category);
    });
  }
}
