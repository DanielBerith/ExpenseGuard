import type { ExpenseCategory, CategoryKind } from "../domain/categories/expense-category.js";
import type { ClaimStatus, ExpenseClaim } from "../domain/claims/expense-claim.js";
import type { DateOnly } from "../domain/common/dates.js";
import { NotFoundError } from "../domain/common/errors.js";
import type { Employee } from "../domain/employees/employee.js";
import type { PriorSpend } from "../domain/policies/policy-evaluator.js";
import type { SpendItem } from "../domain/reporting/monthly-totals.js";
import type { AuditRepositories } from "./audit/audit-service.js";
import type { PageRequest, Paged } from "./common/paging.js";
import type { UnitOfWork } from "./common/ports.js";

export interface EmployeeFilter extends PageRequest {
  search?: string | undefined;
  department?: string | undefined;
  isActive?: boolean | undefined;
}

export interface EmployeeRepository {
  get(id: number): Employee | undefined;
  findByNumber(employeeNumber: string): Employee | undefined;
  emailTaken(email: string, exceptEmployeeId: number | null): boolean;
  /** By employee number. */
  list(filter: EmployeeFilter): Paged<Employee>;
  add(employee: Employee): Employee;
}

export interface CategoryFilter extends PageRequest {
  search?: string | undefined;
  kind?: CategoryKind | undefined;
  isActive?: boolean | undefined;
}

export interface CategoryRepository {
  get(id: number): ExpenseCategory | undefined;
  byIds(ids: readonly number[]): Map<number, ExpenseCategory>;
  codeTaken(code: string): boolean;
  /** By code. */
  list(filter: CategoryFilter): Paged<ExpenseCategory>;
  add(category: ExpenseCategory): ExpenseCategory;
}

export interface ClaimSummary {
  id: number;
  employeeId: number;
  employeeNumber: string;
  employeeName: string;
  title: string;
  status: ClaimStatus;
  total: number;
  lineCount: number;
  createdAt: Date;
  submittedAt: Date | null;
  decidedAt: Date | null;
  paidAt: Date | null;
}

export interface ClaimFilter extends PageRequest {
  employeeId?: number | undefined;
  status?: ClaimStatus | undefined;
  search?: string | undefined;
  submittedFrom?: DateOnly | undefined;
  submittedTo?: DateOnly | undefined;
  minTotal?: number | undefined;
  maxTotal?: number | undefined;
}

export interface SpendFilter {
  statuses: readonly ClaimStatus[];
  from: DateOnly;
  to: DateOnly;
  employeeId?: number | undefined;
  categoryId?: number | undefined;
}

export interface ClaimRepository {
  get(id: number): ExpenseClaim | undefined;
  /** Newest first. */
  list(filter: ClaimFilter): Paged<ClaimSummary>;
  /** The employee's lines on other claims in the given statuses, for the given categories and dates. */
  priorSpend(employeeId: number, exceptClaimId: number, statuses: readonly ClaimStatus[], categoryIds: number[], dates: DateOnly[]): PriorSpend[];
  /** Lines dated in the period on claims in the given statuses, with their employee and category. */
  spendItems(filter: SpendFilter): SpendItem[];
  add(claim: ExpenseClaim): ExpenseClaim;
  remove(claim: ExpenseClaim): void;
}

export interface Repositories extends AuditRepositories {
  employees: EmployeeRepository;
  categories: CategoryRepository;
  claims: ClaimRepository;
}

export type AppUnitOfWork = UnitOfWork<Repositories>;

export function found<T>(value: T | undefined, entityName: string, id: number): T {
  if (value === undefined) {
    throw new NotFoundError(entityName, id);
  }
  return value;
}
