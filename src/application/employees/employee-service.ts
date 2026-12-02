import { z } from "zod";
import { Employee } from "../../domain/employees/employee.js";
import { ConflictError } from "../common/errors.js";
import { mapPage, type Paged } from "../common/paging.js";
import { code, email, object, pagingShape, parse, query, text } from "../common/validation.js";
import { found, type AppUnitOfWork, type Repositories } from "../repositories.js";

export interface EmployeeDto {
  id: number;
  employeeNumber: string;
  displayName: string;
  email: string;
  department: string;
  isActive: boolean;
}

export function toEmployeeDto(employee: Employee): EmployeeDto {
  return {
    id: employee.id,
    employeeNumber: employee.employeeNumber,
    displayName: employee.displayName,
    email: employee.email,
    department: employee.department,
    isActive: employee.isActive,
  };
}

const details = {
  displayName: text(Employee.DisplayNameMaxLength),
  email: email(Employee.EmailMaxLength),
  department: text(Employee.DepartmentMaxLength),
};

export const createEmployeeRequest = object({ employeeNumber: code(Employee.NumberMaxLength), ...details });
export const updateEmployeeRequest = object(details);
export const employeeQuery = z.object({
  search: query.text(100),
  department: query.text(Employee.DepartmentMaxLength),
  isActive: query.boolean(),
  ...pagingShape,
});

const entityName = "Employee";

export class EmployeeService {
  readonly #uow: AppUnitOfWork;

  constructor(uow: AppUnitOfWork) {
    this.#uow = uow;
  }

  list(input: unknown): Paged<EmployeeDto> {
    const filter = parse(employeeQuery, input);
    return this.#uow.read((tx) => mapPage(tx.employees.list(filter), toEmployeeDto));
  }

  get(id: number): EmployeeDto {
    return this.#uow.read((tx) => toEmployeeDto(found(tx.employees.get(id), entityName, id)));
  }

  create(actor: string, input: unknown): Promise<EmployeeDto> {
    const request = parse(createEmployeeRequest, input);
    return this.#uow.write(actor, (tx) => {
      const employee = Employee.create(request.employeeNumber, request.displayName, request.email, request.department);
      if (tx.employees.findByNumber(employee.employeeNumber)) {
        throw new ConflictError(`Employee number ${employee.employeeNumber} is already in use.`);
      }
      ensureEmailIsFree(tx, employee.email, null);
      tx.employees.add(employee);
      tx.save();
      return toEmployeeDto(employee);
    });
  }

  update(actor: string, id: number, input: unknown): Promise<EmployeeDto> {
    const request = parse(updateEmployeeRequest, input);
    return this.#uow.write(actor, (tx) => {
      const employee = found(tx.employees.get(id), entityName, id);
      employee.updateDetails(request.displayName, request.email, request.department);
      ensureEmailIsFree(tx, employee.email, employee.id);
      return toEmployeeDto(employee);
    });
  }

  deactivate(actor: string, id: number): Promise<EmployeeDto> {
    return this.#change(actor, id, (employee) => employee.deactivate());
  }

  activate(actor: string, id: number): Promise<EmployeeDto> {
    return this.#change(actor, id, (employee) => employee.activate());
  }

  #change(actor: string, id: number, change: (employee: Employee) => void): Promise<EmployeeDto> {
    return this.#uow.write(actor, (tx) => {
      const employee = found(tx.employees.get(id), entityName, id);
      change(employee);
      return toEmployeeDto(employee);
    });
  }
}

function ensureEmailIsFree(tx: Repositories, address: string, exceptEmployeeId: number | null): void {
  if (tx.employees.emailTaken(address, exceptEmployeeId)) {
    throw new ConflictError(`Email ${address} is already used by another employee.`);
  }
}
