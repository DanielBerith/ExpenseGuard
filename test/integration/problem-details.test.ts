import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { problem } from "./support/client.js";
import { startApp, type TestApp } from "./support/harness.js";

describe("problem details", () => {
  let t: TestApp;

  beforeEach(async () => {
    t = await startApp();
  });

  afterEach(() => t.close());

  it("returns a 404 problem for an unknown route", async () => {
    const body = problem(await t.client.get("/api/does-not-exist"), 404);
    expect(body.detail).toBe("No endpoint answers GET /api/does-not-exist.");
  });

  it("returns 400 for malformed JSON", async () => {
    const body = problem(await t.client.raw("POST", "/api/employees", '{ "employeeNumber": '), 400);
    expect(body.title).toBe("The request could not be read.");
  });

  it("returns 415 for a body that is not JSON", async () => {
    problem(await t.client.raw("POST", "/api/employees", "employeeNumber=E1", "application/x-www-form-urlencoded"), 415);
  });

  it("does not match a route with a non-numeric id", async () => {
    problem(await t.client.get("/api/claims/abc"), 404);
    problem(await t.client.get("/api/claims/0"), 404);
    problem(await t.client.post("/api/claims/1.5/submit"), 404);
  });

  it("uses the standard shape for validation problems", async () => {
    const body = problem(await t.client.post("/api/claims", { title: "" }), 400);
    expect(body.status).toBe(400);
    expect(body.title).toBe("One or more validation errors occurred.");
    expect(body.type).toContain("rfc9110");
    expect(Object.keys(body.errors).sort()).toEqual(["employeeId", "title"]);
  });

  it("treats a body that is not an object as a validation problem", async () => {
    const body = problem(await t.client.raw("POST", "/api/claims", "[1, 2]"), 400);
    expect(body.errors.body).toEqual(["Must be an object."]);
  });
});
