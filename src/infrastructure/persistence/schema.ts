import { index, integer, real, sqliteTable, text, uniqueIndex } from "drizzle-orm/sqlite-core";

export const auditEntries = sqliteTable(
  "audit_entries",
  {
    id: integer("id").primaryKey({ autoIncrement: true }),
    entityType: text("entity_type").notNull(),
    entityId: text("entity_id").notNull(),
    action: text("action").notNull(),
    summary: text("summary").notNull(),
    changes: text("changes").notNull(),
    actor: text("actor").notNull(),
    occurredAt: text("occurred_at").notNull(),
  },
  (t) => [index("ix_audit_entries_entity").on(t.entityType, t.entityId), index("ix_audit_entries_occurred_at").on(t.occurredAt)],
);

export const employees = sqliteTable(
  "employees",
  {
    id: integer("id").primaryKey({ autoIncrement: true }),
    version: integer("version").notNull(),
    employeeNumber: text("employee_number").notNull(),
    displayName: text("display_name").notNull(),
    email: text("email").notNull(),
    department: text("department").notNull(),
    isActive: integer("is_active", { mode: "boolean" }).notNull(),
  },
  (t) => [uniqueIndex("ux_employees_employee_number").on(t.employeeNumber), uniqueIndex("ux_employees_email").on(t.email)],
);

export const categories = sqliteTable(
  "categories",
  {
    id: integer("id").primaryKey({ autoIncrement: true }),
    version: integer("version").notNull(),
    code: text("code").notNull(),
    name: text("name").notNull(),
    kind: text("kind").notNull(),
    maxPerLine: real("max_per_line"),
    dailyLimit: real("daily_limit"),
    receiptRequiredAbove: real("receipt_required_above"),
    mileageRatePerKm: real("mileage_rate_per_km"),
    isActive: integer("is_active", { mode: "boolean" }).notNull(),
  },
  (t) => [uniqueIndex("ux_categories_code").on(t.code)],
);

export const claims = sqliteTable(
  "claims",
  {
    id: integer("id").primaryKey({ autoIncrement: true }),
    version: integer("version").notNull(),
    employeeId: integer("employee_id")
      .notNull()
      .references(() => employees.id),
    title: text("title").notNull(),
    status: text("status").notNull(),
    total: real("total").notNull(),
    createdAt: text("created_at").notNull(),
    updatedAt: text("updated_at").notNull(),
    submittedAt: text("submitted_at"),
    decidedAt: text("decided_at"),
    paidAt: text("paid_at"),
    paymentReference: text("payment_reference"),
  },
  (t) => [index("ix_claims_employee_status").on(t.employeeId, t.status), index("ix_claims_created_at").on(t.createdAt)],
);

export const expenseLines = sqliteTable(
  "expense_lines",
  {
    id: integer("id").primaryKey({ autoIncrement: true }),
    claimId: integer("claim_id")
      .notNull()
      .references(() => claims.id),
    categoryId: integer("category_id")
      .notNull()
      .references(() => categories.id),
    expenseDate: text("expense_date").notNull(),
    description: text("description").notNull(),
    amount: real("amount").notNull(),
    distanceKm: real("distance_km"),
    mileageRatePerKm: real("mileage_rate_per_km"),
    hasReceipt: integer("has_receipt", { mode: "boolean" }).notNull(),
  },
  (t) => [index("ix_expense_lines_claim").on(t.claimId), index("ix_expense_lines_category_date").on(t.categoryId, t.expenseDate)],
);

export const claimDecisions = sqliteTable(
  "claim_decisions",
  {
    id: integer("id").primaryKey({ autoIncrement: true }),
    claimId: integer("claim_id")
      .notNull()
      .references(() => claims.id),
    level: integer("level").notNull(),
    outcome: text("outcome").notNull(),
    decidedBy: text("decided_by").notNull(),
    comment: text("comment"),
    decidedAt: text("decided_at").notNull(),
  },
  (t) => [index("ix_claim_decisions_claim").on(t.claimId)],
);
