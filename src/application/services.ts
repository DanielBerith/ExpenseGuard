import { AuditService } from "./audit/audit-service.js";
import { CategoryService } from "./categories/category-service.js";
import { ClaimService } from "./claims/claim-service.js";
import { EmployeeService } from "./employees/employee-service.js";
import type { AppUnitOfWork, Repositories } from "./repositories.js";
import { ReportService } from "./reports/report-service.js";

export interface Services {
  employees: EmployeeService;
  categories: CategoryService;
  claims: ClaimService;
  reports: ReportService;
  audit: AuditService<Repositories>;
}

export function createServices(uow: AppUnitOfWork): Services {
  return {
    employees: new EmployeeService(uow),
    categories: new CategoryService(uow),
    claims: new ClaimService(uow),
    reports: new ReportService(uow),
    audit: new AuditService(uow),
  };
}
