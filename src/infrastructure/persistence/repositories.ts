import { and, asc, desc, eq, gte, inArray, lt, lte, ne, or, sql, type SQL } from "drizzle-orm";
import { paged, pageWindow, type Paged } from "../../application/common/paging.js";
import type {
  CategoryFilter,
  CategoryRepository,
  ClaimFilter,
  ClaimRepository,
  ClaimSummary,
  EmployeeFilter,
  EmployeeRepository,
  Repositories,
  SpendFilter,
} from "../../application/repositories.js";
import type { ExpenseCategory } from "../../domain/categories/expense-category.js";
import type { ClaimStatus, ExpenseClaim } from "../../domain/claims/expense-claim.js";
import { addDays, startOfDay, type DateOnly } from "../../domain/common/dates.js";
import type { Employee } from "../../domain/employees/employee.js";
import type { PriorSpend } from "../../domain/policies/policy-evaluator.js";
import type { SpendItem } from "../../domain/reporting/monthly-totals.js";
import { SqliteAuditRepository } from "./audit-repository.js";
import { categoryMapping, claimMapping, employeeMapping, restoreCategory, restoreClaim, restoreEmployee } from "./mappings.js";
import { contains, countRows, equalsIgnoringCase, Repository } from "./repository.js";
import { categories, claimDecisions, claims, employees, expenseLines } from "./schema.js";
import type { RepositoryContext } from "./unit-of-work.js";

function where(conditions: (SQL | undefined)[]): SQL | undefined {
  const present = conditions.filter((c): c is SQL => c !== undefined);
  return present.length > 0 ? and(...present) : undefined;
}

export class SqliteEmployeeRepository extends Repository<Employee> implements EmployeeRepository {
  protected readonly mapping = employeeMapping;

  get(id: number): Employee | undefined {
    const row = this.db.select().from(employees).where(eq(employees.id, id)).get();
    return row ? this.loaded(row.id, () => restoreEmployee(row)) : undefined;
  }

  findByNumber(employeeNumber: string): Employee | undefined {
    const row = this.db.select().from(employees).where(equalsIgnoringCase(employees.employeeNumber, employeeNumber)).get();
    return row ? this.loaded(row.id, () => restoreEmployee(row)) : undefined;
  }

  emailTaken(email: string, exceptEmployeeId: number | null): boolean {
    const filter = where([equalsIgnoringCase(employees.email, email), exceptEmployeeId === null ? undefined : ne(employees.id, exceptEmployeeId)]);
    return countRows(this.db, employees, filter) > 0;
  }

  list(filter: EmployeeFilter): Paged<Employee> {
    const search = filter.search;
    const condition = where([
      search ? or(contains(employees.displayName, search), contains(employees.employeeNumber, search), contains(employees.email, search)) : undefined,
      filter.department ? equalsIgnoringCase(employees.department, filter.department) : undefined,
      filter.isActive === undefined ? undefined : eq(employees.isActive, filter.isActive),
    ]);
    const { page, size, offset } = pageWindow(filter);
    const rows = this.db.select().from(employees).where(condition).orderBy(asc(employees.employeeNumber)).limit(size).offset(offset).all();
    const items = rows.map((row) => this.loaded(row.id, () => restoreEmployee(row)));
    return paged(items, page, size, countRows(this.db, employees, condition));
  }
}

export class SqliteCategoryRepository extends Repository<ExpenseCategory> implements CategoryRepository {
  protected readonly mapping = categoryMapping;

  get(id: number): ExpenseCategory | undefined {
    const row = this.db.select().from(categories).where(eq(categories.id, id)).get();
    return row ? this.loaded(row.id, () => restoreCategory(row)) : undefined;
  }

  byIds(ids: readonly number[]): Map<number, ExpenseCategory> {
    const found = new Map<number, ExpenseCategory>();
    if (ids.length === 0) {
      return found;
    }
    for (const row of this.db.select().from(categories).where(inArray(categories.id, [...ids])).all()) {
      found.set(row.id, this.loaded(row.id, () => restoreCategory(row)));
    }
    return found;
  }

  codeTaken(code: string): boolean {
    return countRows(this.db, categories, equalsIgnoringCase(categories.code, code)) > 0;
  }

  list(filter: CategoryFilter): Paged<ExpenseCategory> {
    const search = filter.search;
    const condition = where([
      search ? or(contains(categories.name, search), contains(categories.code, search)) : undefined,
      filter.kind ? eq(categories.kind, filter.kind) : undefined,
      filter.isActive === undefined ? undefined : eq(categories.isActive, filter.isActive),
    ]);
    const { page, size, offset } = pageWindow(filter);
    const rows = this.db.select().from(categories).where(condition).orderBy(asc(categories.code)).limit(size).offset(offset).all();
    const items = rows.map((row) => this.loaded(row.id, () => restoreCategory(row)));
    return paged(items, page, size, countRows(this.db, categories, condition));
  }
}

const lineCount = sql<number>`(select count(*) from ${expenseLines} where ${expenseLines.claimId} = ${claims.id})`;

function moment(value: string | null): Date | null {
  return value === null ? null : new Date(value);
}

export class SqliteClaimRepository extends Repository<ExpenseClaim> implements ClaimRepository {
  protected readonly mapping = claimMapping;

  get(id: number): ExpenseClaim | undefined {
    const row = this.db.select().from(claims).where(eq(claims.id, id)).get();
    if (!row) {
      return undefined;
    }
    return this.loaded(row.id, () => {
      const lines = this.db.select().from(expenseLines).where(eq(expenseLines.claimId, row.id)).orderBy(asc(expenseLines.id)).all();
      const decisions = this.db.select().from(claimDecisions).where(eq(claimDecisions.claimId, row.id)).orderBy(asc(claimDecisions.id)).all();
      return restoreClaim(row, lines, decisions);
    });
  }

  list(filter: ClaimFilter): Paged<ClaimSummary> {
    const condition = where([
      filter.employeeId === undefined ? undefined : eq(claims.employeeId, filter.employeeId),
      filter.status ? eq(claims.status, filter.status) : undefined,
      filter.search ? contains(claims.title, filter.search) : undefined,
      filter.submittedFrom ? gte(claims.submittedAt, startOfDay(filter.submittedFrom).toISOString()) : undefined,
      filter.submittedTo ? lt(claims.submittedAt, startOfDay(addDays(filter.submittedTo, 1)).toISOString()) : undefined,
      filter.minTotal === undefined ? undefined : gte(claims.total, filter.minTotal),
      filter.maxTotal === undefined ? undefined : lte(claims.total, filter.maxTotal),
    ]);
    const { page, size, offset } = pageWindow(filter);
    const rows = this.db
      .select({
        claim: claims,
        employeeNumber: employees.employeeNumber,
        employeeName: employees.displayName,
        lineCount,
      })
      .from(claims)
      .innerJoin(employees, eq(employees.id, claims.employeeId))
      .where(condition)
      .orderBy(desc(claims.createdAt), desc(claims.id))
      .limit(size)
      .offset(offset)
      .all();
    const items = rows.map(
      ({ claim, employeeNumber, employeeName, lineCount: lines }): ClaimSummary => ({
        id: claim.id,
        employeeId: claim.employeeId,
        employeeNumber,
        employeeName,
        title: claim.title,
        status: claim.status as ClaimStatus,
        total: claim.total,
        lineCount: lines,
        createdAt: new Date(claim.createdAt),
        submittedAt: moment(claim.submittedAt),
        decidedAt: moment(claim.decidedAt),
        paidAt: moment(claim.paidAt),
      }),
    );
    return paged(items, page, size, countRows(this.db, claims, condition));
  }

  priorSpend(employeeId: number, exceptClaimId: number, statuses: readonly ClaimStatus[], categoryIds: number[], dates: DateOnly[]): PriorSpend[] {
    if (categoryIds.length === 0 || dates.length === 0) {
      return [];
    }
    return this.db
      .select({ categoryId: expenseLines.categoryId, expenseDate: expenseLines.expenseDate, amount: expenseLines.amount })
      .from(expenseLines)
      .innerJoin(claims, eq(claims.id, expenseLines.claimId))
      .where(
        and(
          eq(claims.employeeId, employeeId),
          ne(claims.id, exceptClaimId),
          inArray(claims.status, [...statuses]),
          inArray(expenseLines.categoryId, categoryIds),
          inArray(expenseLines.expenseDate, dates),
        ),
      )
      .all();
  }

  spendItems(filter: SpendFilter): SpendItem[] {
    return this.db
      .select({
        employeeId: employees.id,
        employeeNumber: employees.employeeNumber,
        employeeName: employees.displayName,
        categoryId: categories.id,
        categoryCode: categories.code,
        categoryName: categories.name,
        expenseDate: expenseLines.expenseDate,
        amount: expenseLines.amount,
      })
      .from(expenseLines)
      .innerJoin(claims, eq(claims.id, expenseLines.claimId))
      .innerJoin(employees, eq(employees.id, claims.employeeId))
      .innerJoin(categories, eq(categories.id, expenseLines.categoryId))
      .where(
        where([
          inArray(claims.status, [...filter.statuses]),
          gte(expenseLines.expenseDate, filter.from),
          lte(expenseLines.expenseDate, filter.to),
          filter.employeeId === undefined ? undefined : eq(claims.employeeId, filter.employeeId),
          filter.categoryId === undefined ? undefined : eq(expenseLines.categoryId, filter.categoryId),
        ]),
      )
      .all();
  }
}

export function createRepositories(context: RepositoryContext): Repositories {
  return {
    employees: new SqliteEmployeeRepository(context),
    categories: new SqliteCategoryRepository(context),
    claims: new SqliteClaimRepository(context),
    audit: new SqliteAuditRepository(context.db),
  };
}
