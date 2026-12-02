import { describe, expect, it } from "vitest";
import type { DateOnly } from "../../../src/domain/common/dates.js";
import { MonthlyTotalsCalculator, ReportingPeriod, type SpendItem } from "../../../src/domain/reporting/monthly-totals.js";
import { caught } from "../support/builders.js";

const calculator = new MonthlyTotalsCalculator();
const march = new ReportingPeriod(2026, 3);

function item(employee: number, category: number, amount: number, expenseDate: DateOnly = "2026-03-10"): SpendItem {
  return {
    employeeId: employee,
    employeeNumber: `E00${employee}`,
    employeeName: `Employee 00${employee}`,
    categoryId: category,
    categoryCode: ["", "MEALS", "TAXI", "HOTEL"][category] ?? `C${category}`,
    categoryName: ["", "Meals", "Taxi", "Hotel"][category] ?? `Category ${category}`,
    expenseDate,
    amount,
  };
}

describe("MonthlyTotalsCalculator", () => {
  it("totals lines per employee and category", () => {
    const totals = calculator.calculate(march, [item(1, 1, 10.1), item(1, 1, 0.2), item(1, 2, 5)]);
    expect(totals.rows.map((r) => [r.employeeId, r.categoryCode, r.lineCount, r.total])).toEqual([
      [1, "MEALS", 2, 10.3],
      [1, "TAXI", 1, 5],
    ]);
  });

  it("has employee and category subtotals that add up to the grand total", () => {
    const totals = calculator.calculate(march, [item(1, 1, 10), item(2, 1, 20), item(2, 2, 30.55)]);
    expect(totals.employees.map((e) => e.total)).toEqual([10, 50.55]);
    expect(totals.categories.map((c) => c.total)).toEqual([30, 30.55]);
    expect(totals.grandTotal).toBe(60.55);
  });

  it("ignores items outside the month", () => {
    const totals = calculator.calculate(march, [item(1, 1, 10, "2026-02-28"), item(1, 1, 7, "2026-03-31"), item(1, 1, 3, "2026-04-01")]);
    expect([totals.grandTotal, totals.lineCount]).toEqual([7, 1]);
  });

  it("orders rows by employee number, then category code", () => {
    const totals = calculator.calculate(march, [item(2, 2, 1), item(1, 3, 1), item(2, 1, 1), item(1, 1, 1)]);
    expect(totals.rows.map((r) => `${r.employeeNumber}/${r.categoryCode}`)).toEqual(["E001/HOTEL", "E001/MEALS", "E002/MEALS", "E002/TAXI"]);
  });

  it("counts lines in the subtotals", () => {
    const totals = calculator.calculate(march, [item(1, 1, 1), item(1, 2, 1), item(2, 1, 1)]);
    expect(totals.employees.map((e) => e.lineCount)).toEqual([2, 1]);
    expect(totals.categories.map((c) => [c.categoryCode, c.lineCount])).toEqual([
      ["MEALS", 2],
      ["TAXI", 1],
    ]);
    expect(totals.lineCount).toBe(3);
  });

  it("gives an empty report without items", () => {
    const totals = calculator.calculate(march, []);
    expect([totals.rows, totals.employees, totals.categories, totals.lineCount, totals.grandTotal]).toEqual([[], [], [], 0, 0]);
  });

  it("counts a leap day in February", () => {
    const totals = calculator.calculate(new ReportingPeriod(2028, 2), [item(1, 1, 9, "2028-02-29")]);
    expect(totals.grandTotal).toBe(9);
  });

  it("takes names from the items", () => {
    const [row] = calculator.calculate(march, [item(1, 2, 1)]).rows;
    expect([row?.employeeName, row?.categoryName]).toEqual(["Employee 001", "Taxi"]);
  });
});

describe("ReportingPeriod", () => {
  it("checks the year and month", () => {
    expect(caught(() => new ReportingPeriod(1999, 1)).message).toBe("Year must be between 2000 and 2100.");
    expect(caught(() => new ReportingPeriod(2026, 13)).message).toBe("Month must be between 1 and 12.");
    expect(caught(() => new ReportingPeriod(2026, 0)).code).toBe("invalid_period");
  });

  it("knows its first and last day", () => {
    expect([march.firstDay, march.lastDay]).toEqual(["2026-03-01", "2026-03-31"]);
    expect(new ReportingPeriod(2028, 2).lastDay).toBe("2028-02-29");
  });

  it("checks the year and month of a date", () => {
    expect([march.contains("2026-03-01"), march.contains("2026-03-31"), march.contains("2025-03-15"), march.contains("2026-04-01")]).toEqual([
      true,
      true,
      false,
      false,
    ]);
  });

  it("crosses the year boundary going back", () => {
    const previous = new ReportingPeriod(2026, 1).previous();
    expect([previous.year, previous.month]).toEqual([2025, 12]);
  });

  it("uses the year and month of a date", () => {
    const period = ReportingPeriod.containing("2026-11-30");
    expect([period.year, period.month]).toEqual([2026, 11]);
  });
});
