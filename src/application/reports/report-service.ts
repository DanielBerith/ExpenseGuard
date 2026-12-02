import { z } from "zod";
import type { ClaimStatus } from "../../domain/claims/expense-claim.js";
import { dateOf, monthOf } from "../../domain/common/dates.js";
import {
  MonthlyTotalsCalculator,
  ReportingPeriod,
  type CategoryTotal,
  type EmployeeTotal,
  type MonthlyTotalRow,
} from "../../domain/reporting/monthly-totals.js";
import { pageOf, type Paged } from "../common/paging.js";
import { pagingShape, parse, query } from "../common/validation.js";
import type { AppUnitOfWork } from "../repositories.js";

const decidedStatuses: readonly ClaimStatus[] = ["Approved", "Paid"];
const decidedAndPendingStatuses: readonly ClaimStatus[] = ["Submitted", "Approved", "Paid"];

export const monthlyTotalsQuery = z
  .object({
    year: query.integer(ReportingPeriod.MinYear, ReportingPeriod.MaxYear),
    month: query.integer(1, 12),
    employeeId: query.id(),
    categoryId: query.id(),
    includeSubmitted: query.boolean(),
    ...pagingShape,
  })
  .superRefine((value, ctx) => {
    if (value.month !== undefined && value.year === undefined) {
      ctx.addIssue({ code: "custom", message: "Required when month is given.", path: ["year"] });
    }
  });

export interface MonthlyTotalsResponse {
  year: number;
  month: number;
  statusesIncluded: ClaimStatus[];
  rows: Paged<MonthlyTotalRow>;
  employeeTotals: EmployeeTotal[];
  categoryTotals: CategoryTotal[];
  lineCount: number;
  grandTotal: number;
}

const calculator = new MonthlyTotalsCalculator();

export class ReportService {
  readonly #uow: AppUnitOfWork;

  constructor(uow: AppUnitOfWork) {
    this.#uow = uow;
  }

  /** Totals per employee and category for a month, by expense date. Rows are paged; the totals cover every row. */
  monthlyTotals(input: unknown): MonthlyTotalsResponse {
    const request = parse(monthlyTotalsQuery, input);
    return this.#uow.read((tx) => {
      const today = dateOf(tx.now);
      const period =
        request.year !== undefined ? new ReportingPeriod(request.year, request.month ?? monthOf(today)) : ReportingPeriod.containing(today);
      const statuses = request.includeSubmitted === true ? decidedAndPendingStatuses : decidedStatuses;
      const items = tx.claims.spendItems({
        statuses,
        from: period.firstDay,
        to: period.lastDay,
        employeeId: request.employeeId,
        categoryId: request.categoryId,
      });
      const totals = calculator.calculate(period, items);
      return {
        year: period.year,
        month: period.month,
        statusesIncluded: [...statuses],
        rows: pageOf(totals.rows, request),
        employeeTotals: totals.employees,
        categoryTotals: totals.categories,
        lineCount: totals.lineCount,
        grandTotal: totals.grandTotal,
      };
    });
  }
}
