import { buildApp, type App } from "../../../src/api/app.js";
import { addDays, dateOf, type DateOnly } from "../../../src/domain/common/dates.js";
import { applyMigrations, openDatabase, type AppDatabase } from "../../../src/infrastructure/persistence/database.js";
import { seedSampleData } from "../../../src/infrastructure/seeding/sample-data.js";
import { ManualClock } from "../../../src/infrastructure/time/clocks.js";
import { created, EventRecorder, ok, TestClient, uniqueCode, type ApiResponse } from "./client.js";

export const StartTime = new Date("2026-03-16T09:00:00Z");
export const Today: DateOnly = dateOf(StartTime);
export const Yesterday: DateOnly = addDays(Today, -1);

export interface TestApp {
  app: App;
  database: AppDatabase;
  clock: ManualClock;
  client: TestClient;
  api: ExpenseApi;
  events: EventRecorder;
  close(): Promise<void>;
}

/** A fresh app on an in-memory database with a manual clock, with every claim event recorded. */
export async function startApp(options: { seed?: boolean; actor?: string } = {}): Promise<TestApp> {
  const database = openDatabase(":memory:");
  applyMigrations(database);
  const clock = new ManualClock(StartTime);
  const app = buildApp({ database, clock });
  const events = new EventRecorder();
  for (const type of ["ClaimSubmitted", "ClaimApproved", "ClaimRejected"]) {
    app.events.register(type, events.handle);
  }
  if (options.seed) {
    await seedSampleData(app.services, clock);
  }
  await app.server.ready();
  const client = new TestClient(app.server, options.actor ?? "tester");
  return { app, database, clock, client, api: new ExpenseApi(client), events, close: () => app.server.close() };
}

export interface LineInput {
  amount?: number | null;
  date?: DateOnly;
  receipt?: boolean;
  distanceKm?: number | null;
  description?: string;
}

export interface CategoryInput {
  maxPerLine?: number | null;
  dailyLimit?: number | null;
  receiptRequiredAbove?: number | null;
  kind?: "Standard" | "Mileage";
  mileageRatePerKm?: number | null;
  name?: string;
}

/** Calls to the API for arranging test data. */
export class ExpenseApi {
  readonly client: TestClient;

  constructor(client: TestClient) {
    this.client = client;
  }

  async createEmployee(options: { department?: string; displayName?: string } = {}): Promise<any> {
    const number = uniqueCode("E");
    return created(
      await this.client.post("/api/employees", {
        employeeNumber: number,
        displayName: options.displayName ?? `Employee ${number}`,
        email: `${number.toLowerCase()}@example.com`,
        department: options.department ?? "Department A",
      }),
    );
  }

  async createCategory(options: CategoryInput = {}): Promise<any> {
    const code = uniqueCode("C");
    return created(
      await this.client.post("/api/categories", {
        code,
        name: options.name ?? `Category ${code}`,
        kind: options.kind ?? "Standard",
        maxPerLine: options.maxPerLine ?? null,
        dailyLimit: options.dailyLimit ?? null,
        receiptRequiredAbove: options.receiptRequiredAbove ?? null,
        mileageRatePerKm: options.mileageRatePerKm ?? null,
      }),
    );
  }

  async createClaim(employeeId: number, title = "Test claim"): Promise<any> {
    return created(await this.client.post("/api/claims", { employeeId, title }));
  }

  postLine(claimId: number, line: Record<string, unknown>): Promise<ApiResponse> {
    return this.client.post(`/api/claims/${claimId}/lines`, line);
  }

  lineBody(categoryId: number, input: LineInput = {}): Record<string, unknown> {
    return {
      categoryId,
      expenseDate: input.date ?? Yesterday,
      description: input.description ?? "Expense",
      amount: input.amount === undefined ? 20 : input.amount,
      distanceKm: input.distanceKm ?? null,
      hasReceipt: input.receipt ?? true,
    };
  }

  async addLine(claimId: number, categoryId: number, input: LineInput = {}): Promise<any> {
    return created(await this.postLine(claimId, this.lineBody(categoryId, input)));
  }

  getClaim(claimId: number): Promise<any> {
    return this.client.getOk(`/api/claims/${claimId}`);
  }

  submit(claimId: number): Promise<ApiResponse> {
    return this.client.post(`/api/claims/${claimId}/submit`);
  }

  approve(claimId: number, comment: string | null = null): Promise<ApiResponse> {
    return this.client.post(`/api/claims/${claimId}/approve`, { comment });
  }

  reject(claimId: number, reason: string | null): Promise<ApiResponse> {
    return this.client.post(`/api/claims/${claimId}/reject`, { reason });
  }

  pay(claimId: number, paymentReference: string | null = null): Promise<ApiResponse> {
    return this.client.post(`/api/claims/${claimId}/pay`, { paymentReference });
  }

  /** A new employee, an unrestricted category and a draft claim with one line. */
  async draftClaim(amount = 20, date: DateOnly = Yesterday, title = "Test claim"): Promise<{ employee: any; category: any; claim: any }> {
    const employee = await this.createEmployee();
    const category = await this.createCategory();
    const claim = await this.createClaim(employee.id, title);
    await this.addLine(claim.id, category.id, { amount, date });
    return { employee, category, claim: await this.getClaim(claim.id) };
  }

  async submittedClaim(amount = 20): Promise<any> {
    const draft = await this.draftClaim(amount);
    return ok(await this.submit(draft.claim.id));
  }

  async approvedClaim(amount = 20): Promise<any> {
    const submitted = await this.submittedClaim(amount);
    return ok(await this.approve(submitted.id));
  }
}
