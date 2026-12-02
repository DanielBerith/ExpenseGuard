import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { created, fieldErrors, ok, problem, uniqueCode } from "./support/client.js";
import { startApp, type TestApp } from "./support/harness.js";

describe("employees api", () => {
  let t: TestApp;

  beforeEach(async () => {
    t = await startApp();
  });

  afterEach(() => t.close());

  it("creates an employee with a location and normalised values", async () => {
    const res = await t.client.post("/api/employees", {
      employeeNumber: " e-901 ",
      displayName: "Employee 901",
      email: "USER901@Example.com",
      department: "Department A",
    });
    const employee = created(res);
    expect(res.location).toBe(`/api/employees/${employee.id}`);
    expect(employee.employeeNumber).toBe("E-901");
    expect(employee.email).toBe("user901@example.com");
    expect(employee.isActive).toBe(true);
  });

  it("returns an employee by id", async () => {
    const employee = await t.api.createEmployee();
    expect(await t.client.getOk(`/api/employees/${employee.id}`)).toEqual(employee);
  });

  it("returns a 404 problem for an unknown employee", async () => {
    const body = problem(await t.client.get("/api/employees/999999"), 404);
    expect(body.detail).toBe("Employee 999999 was not found.");
  });

  it("returns field errors for invalid values", async () => {
    const res = await t.client.post("/api/employees", { employeeNumber: "E 1", displayName: "", email: "not-an-email", department: null });
    const body = problem(res, 400);
    expect(fieldErrors(body, "employeeNumber")).toEqual(["Can only contain letters, digits and dashes."]);
    expect(fieldErrors(body, "displayName")).toEqual(["Required."]);
    expect(fieldErrors(body, "email")).toEqual(["Must be a valid email address."]);
    expect(fieldErrors(body, "department")).toEqual(["Required."]);
  });

  it("treats a duplicate employee number as a conflict whatever its case", async () => {
    const existing = await t.api.createEmployee();
    const res = await t.client.post("/api/employees", {
      employeeNumber: existing.employeeNumber.toLowerCase(),
      displayName: "Employee X",
      email: "other.x@example.com",
      department: "Department A",
    });
    expect(problem(res, 409).detail).toContain(existing.employeeNumber);
  });

  it("treats a duplicate email as a conflict", async () => {
    const existing = await t.api.createEmployee();
    const res = await t.client.post("/api/employees", {
      employeeNumber: uniqueCode("E"),
      displayName: "Employee Y",
      email: existing.email.toUpperCase(),
      department: "Department A",
    });
    expect(problem(res, 409).detail).toBe(`Email ${existing.email} is already used by another employee.`);
  });

  it("updates the details but not the number", async () => {
    const employee = await t.api.createEmployee();
    const updated = ok(
      await t.client.put(`/api/employees/${employee.id}`, { displayName: "Employee Renamed", email: employee.email, department: "Department B" }),
    );
    expect(updated.displayName).toBe("Employee Renamed");
    expect(updated.department).toBe("Department B");
    expect(updated.employeeNumber).toBe(employee.employeeNumber);
  });

  it("refuses an update to an email used by someone else", async () => {
    const first = await t.api.createEmployee();
    const second = await t.api.createEmployee();
    const res = await t.client.put(`/api/employees/${second.id}`, { displayName: second.displayName, email: first.email, department: second.department });
    problem(res, 409);
  });

  it("returns 404 when updating an unknown employee", async () => {
    const res = await t.client.put("/api/employees/999999", { displayName: "Employee", email: "user999@example.com", department: "Department A" });
    problem(res, 404);
  });

  it("deactivates and activates", async () => {
    const employee = await t.api.createEmployee();
    expect(ok(await t.client.post(`/api/employees/${employee.id}/deactivate`)).isActive).toBe(false);
    expect(ok(await t.client.post(`/api/employees/${employee.id}/activate`)).isActive).toBe(true);
  });

  it("breaks a business rule when deactivating twice", async () => {
    const employee = await t.api.createEmployee();
    await t.client.post(`/api/employees/${employee.id}/deactivate`);
    const body = problem(await t.client.post(`/api/employees/${employee.id}/deactivate`), 422);
    expect(body.code).toBe("employee_already_inactive");
  });

  it("filters by department, ignoring case, and by the active flag", async () => {
    const active = await t.api.createEmployee({ department: "Department C" });
    const inactive = await t.api.createEmployee({ department: "Department C" });
    await t.api.createEmployee();
    await t.client.post(`/api/employees/${inactive.id}/deactivate`);

    const all = await t.client.getOk("/api/employees?department=department%20c");
    const onlyActive = await t.client.getOk("/api/employees?department=Department%20C&isActive=true");

    expect(all.totalCount).toBe(2);
    expect(onlyActive.items.map((e: any) => e.id)).toEqual([active.id]);
  });

  it("takes wildcards in a search literally", async () => {
    const match = await t.api.createEmployee({ displayName: "Employee 100% match" });
    await t.api.createEmployee({ displayName: "Employee 1000 other" });
    const result = await t.client.getOk(`/api/employees?search=${encodeURIComponent("100%")}`);
    expect(result.items.map((e: any) => e.id)).toEqual([match.id]);
  });

  it("pages in employee number order", async () => {
    for (let i = 0; i < 5; i++) {
      await t.api.createEmployee();
    }
    const first = await t.client.getOk("/api/employees?pageSize=2&page=1");
    const third = await t.client.getOk("/api/employees?pageSize=2&page=3");
    expect(first.totalCount).toBe(5);
    expect(first.totalPages).toBe(3);
    expect(first.items).toHaveLength(2);
    expect(first.hasNextPage).toBe(true);
    expect(third.items).toHaveLength(1);
    expect(third.hasNextPage).toBe(false);
    expect(first.items[0].employeeNumber < first.items[1].employeeNumber).toBe(true);
  });

  it("rejects invalid paging", async () => {
    const body = problem(await t.client.get("/api/employees?page=0&pageSize=1000"), 400);
    expect(fieldErrors(body, "page")).toEqual(["Must be between 1 and 100000."]);
    expect(fieldErrors(body, "pageSize")).toEqual(["Must be between 1 and 100."]);
  });
});
