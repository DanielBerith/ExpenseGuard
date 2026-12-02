import { SystemActor, type Clock } from "../../application/common/ports.js";
import type { Services } from "../../application/services.js";
import { addDays, addMonths, dateOf, firstOfMonth, type DateOnly } from "../../domain/common/dates.js";

interface LineInput {
  categoryId: number;
  expenseDate: DateOnly;
  description: string;
  amount?: number;
  distanceKm?: number;
  hasReceipt?: boolean;
}

/**
 * Adds sample data that shows every case: a claim in each status, a draft that passes policy, drafts that break each
 * rule, an inactive employee and category, and approved spending in the previous month for the report. Dates are
 * relative to today so the data stays meaningful. Returns false when data is already present.
 */
export async function seedSampleData(services: Services, clock: Clock): Promise<boolean> {
  if (services.employees.list({ pageSize: "1" }).totalCount > 0) {
    return false;
  }
  const actor = SystemActor;
  const today = dateOf(clock.now());
  const previousMonth = firstOfMonth(addMonths(today, -1));
  const day = (offset: number): DateOnly => addDays(previousMonth, offset);

  const employee = async (number: string, index: number, department: string) =>
    (
      await services.employees.create(actor, {
        employeeNumber: number,
        displayName: `Employee ${String(index).padStart(3, "0")}`,
        email: `user${index}@example.com`,
        department,
      })
    ).id;
  const e1 = await employee("E001", 1, "Department A");
  const e2 = await employee("E002", 2, "Department A");
  const e3 = await employee("E003", 3, "Department B");
  const e4 = await employee("E004", 4, "Department B");

  const category = async (
    code: string,
    name: string,
    maxPerLine: number,
    dailyLimit: number | null,
    receiptRequiredAbove: number | null,
    mileageRatePerKm: number | null = null,
  ) =>
    (
      await services.categories.create(actor, {
        code,
        name,
        kind: mileageRatePerKm === null ? "Standard" : "Mileage",
        maxPerLine,
        dailyLimit,
        receiptRequiredAbove,
        mileageRatePerKm,
      })
    ).id;
  const meals = await category("MEALS", "Meals", 60, 100, 25);
  const transport = await category("TRANSPORT", "Public transport", 500, null, 50);
  const lodging = await category("LODGING", "Accommodation", 250, 250, 0);
  const mileage = await category("MILEAGE", "Mileage", 300, null, null, 0.45);
  const supplies = await category("SUPPLIES", "Office supplies", 100, null, 20);
  const gifts = await category("GIFTS", "Gifts", 50, null, 0);

  const claim = async (employeeId: number, title: string, lines: LineInput[]) => {
    const { id } = await services.claims.create(actor, { employeeId, title });
    for (const line of lines) {
      await services.claims.addLine(actor, id, line);
    }
    return id;
  };

  const paid = await claim(e1, "Site visit to Sample Property 1", [
    { categoryId: lodging, expenseDate: day(2), description: "Hotel night", amount: 180, hasReceipt: true },
    { categoryId: meals, expenseDate: day(2), description: "Dinner", amount: 45, hasReceipt: true },
    { categoryId: mileage, expenseDate: day(2), description: "Drive to Sample Property 1", distanceKm: 120 },
  ]);
  await services.claims.submit(actor, paid);
  await services.claims.approve(actor, paid, { comment: "Within policy." });
  await services.claims.pay(actor, paid, { paymentReference: "PAY-0001" });

  const approved = await claim(e2, "Training course", [
    { categoryId: lodging, expenseDate: day(5), description: "Hotel night", amount: 180, hasReceipt: true },
    { categoryId: transport, expenseDate: day(5), description: "Train ticket", amount: 64.5, hasReceipt: true },
    { categoryId: supplies, expenseDate: day(6), description: "Notebook", amount: 12 },
  ]);
  await services.claims.submit(actor, approved);
  await services.claims.approve(actor, approved, {});

  const rejected = await claim(e3, "Team lunch", [
    { categoryId: meals, expenseDate: day(9), description: "Lunch with Supplier A", amount: 55, hasReceipt: true },
  ]);
  await services.claims.submit(actor, rejected);
  await services.claims.reject(actor, rejected, { reason: "Supplier meals are paid by the supplier budget." });

  const submitted = await claim(e1, "Office supplies", [
    { categoryId: supplies, expenseDate: today, description: "Printer paper", amount: 18.4 },
    { categoryId: mileage, expenseDate: today, description: "Trip to Supplier B", distanceKm: 35.5 },
  ]);
  await services.claims.submit(actor, submitted);

  await claim(e2, "Client meeting", [
    { categoryId: meals, expenseDate: today, description: "Coffee", amount: 8.2 },
    { categoryId: transport, expenseDate: today, description: "Bus fare", amount: 4.8 },
  ]);

  await claim(e3, "Conference week", [
    { categoryId: meals, expenseDate: day(14), description: "Conference dinner", amount: 75, hasReceipt: true },
    { categoryId: meals, expenseDate: day(14), description: "Lunch", amount: 40 },
    { categoryId: transport, expenseDate: addDays(today, 5), description: "Taxi to the venue", amount: 30 },
  ]);

  await claim(e2, "Second night", [
    { categoryId: lodging, expenseDate: day(5), description: "Hotel night", amount: 120, hasReceipt: true },
    { categoryId: gifts, expenseDate: day(5), description: "Gift for the host", amount: 20, hasReceipt: true },
  ]);

  await services.categories.deactivate(actor, gifts);
  await services.employees.deactivate(actor, e4);
  return true;
}
