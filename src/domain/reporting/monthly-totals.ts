import { addMonths, lastOfMonth, monthOf, yearOf, type DateOnly } from "../common/dates.js";
import { BusinessRuleError } from "../common/errors.js";
import { sumBy } from "../common/numbers.js";

export class ReportingPeriod {
  static readonly MinYear = 2000;
  static readonly MaxYear = 2100;

  readonly year: number;
  readonly month: number;

  constructor(year: number, month: number) {
    if (!Number.isInteger(year) || year < ReportingPeriod.MinYear || year > ReportingPeriod.MaxYear) {
      throw new BusinessRuleError("invalid_period", `Year must be between ${ReportingPeriod.MinYear} and ${ReportingPeriod.MaxYear}.`);
    }
    if (!Number.isInteger(month) || month < 1 || month > 12) {
      throw new BusinessRuleError("invalid_period", "Month must be between 1 and 12.");
    }
    this.year = year;
    this.month = month;
  }

  static containing(date: DateOnly): ReportingPeriod {
    return new ReportingPeriod(yearOf(date), monthOf(date));
  }

  get firstDay(): DateOnly {
    return `${String(this.year).padStart(4, "0")}-${String(this.month).padStart(2, "0")}-01`;
  }

  get lastDay(): DateOnly {
    return lastOfMonth(this.firstDay);
  }

  contains(date: DateOnly): boolean {
    return yearOf(date) === this.year && monthOf(date) === this.month;
  }

  previous(): ReportingPeriod {
    return ReportingPeriod.containing(addMonths(this.firstDay, -1));
  }
}

/** One expense line as the monthly report sees it. */
export interface SpendItem {
  employeeId: number;
  employeeNumber: string;
  employeeName: string;
  categoryId: number;
  categoryCode: string;
  categoryName: string;
  expenseDate: DateOnly;
  amount: number;
}

export interface MonthlyTotalRow {
  employeeId: number;
  employeeNumber: string;
  employeeName: string;
  categoryId: number;
  categoryCode: string;
  categoryName: string;
  lineCount: number;
  total: number;
}

export interface EmployeeTotal {
  employeeId: number;
  employeeNumber: string;
  employeeName: string;
  lineCount: number;
  total: number;
}

export interface CategoryTotal {
  categoryId: number;
  categoryCode: string;
  categoryName: string;
  lineCount: number;
  total: number;
}

export interface MonthlyTotals {
  period: ReportingPeriod;
  rows: MonthlyTotalRow[];
  employees: EmployeeTotal[];
  categories: CategoryTotal[];
  lineCount: number;
  grandTotal: number;
}

function byText<T>(select: (item: T) => string): (a: T, b: T) => number {
  return (a, b) => {
    const x = select(a);
    const y = select(b);
    return x < y ? -1 : x > y ? 1 : 0;
  };
}

/** Totals expense lines per employee and category for one month, by expense date. */
export class MonthlyTotalsCalculator {
  calculate(period: ReportingPeriod, items: Iterable<SpendItem>): MonthlyTotals {
    const inPeriod = [...items].filter((item) => period.contains(item.expenseDate));

    const rowsByKey = new Map<string, MonthlyTotalRow>();
    for (const item of inPeriod) {
      const key = `${item.employeeId}|${item.categoryId}`;
      const row = rowsByKey.get(key) ?? {
        employeeId: item.employeeId,
        employeeNumber: item.employeeNumber,
        employeeName: item.employeeName,
        categoryId: item.categoryId,
        categoryCode: item.categoryCode,
        categoryName: item.categoryName,
        lineCount: 0,
        total: 0,
      };
      row.lineCount += 1;
      row.total = sumBy([row.total, item.amount], (n) => n);
      rowsByKey.set(key, row);
    }
    const rows = [...rowsByKey.values()].sort(
      (a, b) => byText<MonthlyTotalRow>((r) => r.employeeNumber)(a, b) || byText<MonthlyTotalRow>((r) => r.categoryCode)(a, b),
    );

    const employees = new Map<number, EmployeeTotal>();
    const categories = new Map<number, CategoryTotal>();
    for (const row of rows) {
      const employee = employees.get(row.employeeId) ?? {
        employeeId: row.employeeId,
        employeeNumber: row.employeeNumber,
        employeeName: row.employeeName,
        lineCount: 0,
        total: 0,
      };
      employee.lineCount += row.lineCount;
      employee.total = sumBy([employee.total, row.total], (n) => n);
      employees.set(row.employeeId, employee);

      const category = categories.get(row.categoryId) ?? {
        categoryId: row.categoryId,
        categoryCode: row.categoryCode,
        categoryName: row.categoryName,
        lineCount: 0,
        total: 0,
      };
      category.lineCount += row.lineCount;
      category.total = sumBy([category.total, row.total], (n) => n);
      categories.set(row.categoryId, category);
    }

    return {
      period,
      rows,
      employees: [...employees.values()].sort(byText((e) => e.employeeNumber)),
      categories: [...categories.values()].sort(byText((c) => c.categoryCode)),
      lineCount: inPeriod.length,
      grandTotal: sumBy(inPeriod, (item) => item.amount),
    };
  }
}
