import type { ExpenseCategory } from "../../domain/categories/expense-category.js";
import { ExpenseClaim } from "../../domain/claims/expense-claim.js";
import type { Paged } from "../common/paging.js";
import type { Transaction } from "../common/ports.js";
import { parse } from "../common/validation.js";
import { found, type AppUnitOfWork, type ClaimSummary, type Repositories } from "../repositories.js";
import {
  approveClaimRequest,
  claimQuery,
  createClaimRequest,
  lineAmountCheck,
  lineRequest,
  payClaimRequest,
  rejectClaimRequest,
  toClaimDto,
  toLineDetails,
  toLineDto,
  updateClaimRequest,
  type ClaimDetailDto,
  type ExpenseLineDto,
  type PolicyCheckDto,
} from "./claim-contracts.js";
import { checkPolicy } from "./policy-check.js";

type Tx = Transaction<Repositories>;

const entityName = "Claim";

function load(tx: Tx, id: number): ExpenseClaim {
  return found(tx.claims.get(id), entityName, id);
}

function categoryFor(tx: Tx, categoryId: number): ExpenseCategory {
  return found(tx.categories.get(categoryId), "Category", categoryId);
}

function detailOf(tx: Tx, claim: ExpenseClaim): ClaimDetailDto {
  const employee = found(tx.employees.get(claim.employeeId), "Employee", claim.employeeId);
  const categories = tx.categories.byIds([...new Set(claim.lines.map((line) => line.categoryId))]);
  return toClaimDto(claim, employee, categories);
}

export class ClaimService {
  readonly #uow: AppUnitOfWork;

  constructor(uow: AppUnitOfWork) {
    this.#uow = uow;
  }

  list(input: unknown): Paged<ClaimSummary> {
    const filter = parse(claimQuery, input);
    return this.#uow.read((tx) => tx.claims.list(filter));
  }

  get(id: number): ClaimDetailDto {
    return this.#uow.read((tx) => detailOf(tx, load(tx, id)));
  }

  create(actor: string, input: unknown): Promise<ClaimDetailDto> {
    const request = parse(createClaimRequest, input);
    return this.#uow.write(actor, (tx) => {
      const employee = found(tx.employees.get(request.employeeId), "Employee", request.employeeId);
      const claim = tx.claims.add(ExpenseClaim.create(employee, request.title, tx.now));
      tx.save();
      return detailOf(tx, claim);
    });
  }

  update(actor: string, id: number, input: unknown): Promise<ClaimDetailDto> {
    const request = parse(updateClaimRequest, input);
    return this.#uow.write(actor, (tx) => {
      const claim = load(tx, id);
      claim.retitle(request.title, tx.now);
      return detailOf(tx, claim);
    });
  }

  delete(actor: string, id: number): Promise<void> {
    return this.#uow.write(actor, (tx) => {
      const claim = load(tx, id);
      claim.ensureCanBeDeleted();
      tx.claims.remove(claim);
    });
  }

  addLine(actor: string, claimId: number, input: unknown): Promise<ExpenseLineDto> {
    const request = parse(lineRequest, input, lineAmountCheck);
    return this.#uow.write(actor, (tx) => {
      const claim = load(tx, claimId);
      const category = categoryFor(tx, request.categoryId);
      const line = claim.addLine(category, toLineDetails(request), tx.now);
      tx.save();
      return toLineDto(line, category);
    });
  }

  updateLine(actor: string, claimId: number, lineId: number, input: unknown): Promise<ExpenseLineDto> {
    const request = parse(lineRequest, input, lineAmountCheck);
    return this.#uow.write(actor, (tx) => {
      const claim = load(tx, claimId);
      const category = categoryFor(tx, request.categoryId);
      const line = claim.updateLine(lineId, category, toLineDetails(request), tx.now);
      return toLineDto(line, category);
    });
  }

  removeLine(actor: string, claimId: number, lineId: number): Promise<void> {
    return this.#uow.write(actor, (tx) => {
      load(tx, claimId).removeLine(lineId, tx.now);
    });
  }

  checkPolicy(id: number): PolicyCheckDto {
    return this.#uow.read((tx) => {
      const claim = load(tx, id);
      const result = checkPolicy(tx, claim);
      return { claimId: claim.id, passed: result.violations.length === 0, violations: result.violations };
    });
  }

  submit(actor: string, id: number): Promise<ClaimDetailDto> {
    return this.#uow.write(actor, (tx) => {
      const claim = load(tx, id);
      ExpenseClaim.transitions.ensureCanTransition(claim.status, "Submitted");
      claim.submit(checkPolicy(tx, claim), tx.now);
      return detailOf(tx, claim);
    });
  }

  approve(actor: string, id: number, input: unknown): Promise<ClaimDetailDto> {
    const request = parse(approveClaimRequest, input);
    return this.#decide(actor, id, (claim, now) => claim.approve(actor, request.comment, now));
  }

  reject(actor: string, id: number, input: unknown): Promise<ClaimDetailDto> {
    const request = parse(rejectClaimRequest, input);
    return this.#decide(actor, id, (claim, now) => claim.reject(actor, request.reason, now));
  }

  pay(actor: string, id: number, input: unknown): Promise<ClaimDetailDto> {
    const request = parse(payClaimRequest, input);
    return this.#decide(actor, id, (claim, now) => claim.markPaid(request.paymentReference, now));
  }

  #decide(actor: string, id: number, decide: (claim: ExpenseClaim, now: Date) => void): Promise<ClaimDetailDto> {
    return this.#uow.write(actor, (tx) => {
      const claim = load(tx, id);
      decide(claim, tx.now);
      return detailOf(tx, claim);
    });
  }
}
