CREATE TABLE `audit_entries` (
	`id` integer PRIMARY KEY AUTOINCREMENT NOT NULL,
	`entity_type` text NOT NULL,
	`entity_id` text NOT NULL,
	`action` text NOT NULL,
	`summary` text NOT NULL,
	`changes` text NOT NULL,
	`actor` text NOT NULL,
	`occurred_at` text NOT NULL
);
--> statement-breakpoint
CREATE INDEX `ix_audit_entries_entity` ON `audit_entries` (`entity_type`,`entity_id`);--> statement-breakpoint
CREATE INDEX `ix_audit_entries_occurred_at` ON `audit_entries` (`occurred_at`);--> statement-breakpoint
CREATE TABLE `categories` (
	`id` integer PRIMARY KEY AUTOINCREMENT NOT NULL,
	`version` integer NOT NULL,
	`code` text NOT NULL,
	`name` text NOT NULL,
	`kind` text NOT NULL,
	`max_per_line` real,
	`daily_limit` real,
	`receipt_required_above` real,
	`mileage_rate_per_km` real,
	`is_active` integer NOT NULL
);
--> statement-breakpoint
CREATE UNIQUE INDEX `ux_categories_code` ON `categories` (`code`);--> statement-breakpoint
CREATE TABLE `claim_decisions` (
	`id` integer PRIMARY KEY AUTOINCREMENT NOT NULL,
	`claim_id` integer NOT NULL,
	`level` integer NOT NULL,
	`outcome` text NOT NULL,
	`decided_by` text NOT NULL,
	`comment` text,
	`decided_at` text NOT NULL,
	FOREIGN KEY (`claim_id`) REFERENCES `claims`(`id`) ON UPDATE no action ON DELETE no action
);
--> statement-breakpoint
CREATE INDEX `ix_claim_decisions_claim` ON `claim_decisions` (`claim_id`);--> statement-breakpoint
CREATE TABLE `claims` (
	`id` integer PRIMARY KEY AUTOINCREMENT NOT NULL,
	`version` integer NOT NULL,
	`employee_id` integer NOT NULL,
	`title` text NOT NULL,
	`status` text NOT NULL,
	`total` real NOT NULL,
	`created_at` text NOT NULL,
	`updated_at` text NOT NULL,
	`submitted_at` text,
	`decided_at` text,
	`paid_at` text,
	`payment_reference` text,
	FOREIGN KEY (`employee_id`) REFERENCES `employees`(`id`) ON UPDATE no action ON DELETE no action
);
--> statement-breakpoint
CREATE INDEX `ix_claims_employee_status` ON `claims` (`employee_id`,`status`);--> statement-breakpoint
CREATE INDEX `ix_claims_created_at` ON `claims` (`created_at`);--> statement-breakpoint
CREATE TABLE `employees` (
	`id` integer PRIMARY KEY AUTOINCREMENT NOT NULL,
	`version` integer NOT NULL,
	`employee_number` text NOT NULL,
	`display_name` text NOT NULL,
	`email` text NOT NULL,
	`department` text NOT NULL,
	`is_active` integer NOT NULL
);
--> statement-breakpoint
CREATE UNIQUE INDEX `ux_employees_employee_number` ON `employees` (`employee_number`);--> statement-breakpoint
CREATE UNIQUE INDEX `ux_employees_email` ON `employees` (`email`);--> statement-breakpoint
CREATE TABLE `expense_lines` (
	`id` integer PRIMARY KEY AUTOINCREMENT NOT NULL,
	`claim_id` integer NOT NULL,
	`category_id` integer NOT NULL,
	`expense_date` text NOT NULL,
	`description` text NOT NULL,
	`amount` real NOT NULL,
	`distance_km` real,
	`mileage_rate_per_km` real,
	`has_receipt` integer NOT NULL,
	FOREIGN KEY (`claim_id`) REFERENCES `claims`(`id`) ON UPDATE no action ON DELETE no action,
	FOREIGN KEY (`category_id`) REFERENCES `categories`(`id`) ON UPDATE no action ON DELETE no action
);
--> statement-breakpoint
CREATE INDEX `ix_expense_lines_claim` ON `expense_lines` (`claim_id`);--> statement-breakpoint
CREATE INDEX `ix_expense_lines_category_date` ON `expense_lines` (`category_id`,`expense_date`);