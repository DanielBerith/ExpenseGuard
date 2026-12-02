import type { FastifyInstance } from "fastify";
import type { Services } from "../../application/services.js";
import { actorOf, created, idParam } from "../http.js";

export function employeeRoutes(app: FastifyInstance, { employees }: Services): void {
  const base = "/api/employees";
  app.get(base, async (request) => employees.list(request.query));
  app.get(`${base}/:id`, async (request) => employees.get(idParam(request)));
  app.post(base, async (request, reply) => created(reply, base, await employees.create(actorOf(request), request.body)));
  app.put(`${base}/:id`, async (request) => employees.update(actorOf(request), idParam(request), request.body));
  app.post(`${base}/:id/deactivate`, async (request) => employees.deactivate(actorOf(request), idParam(request)));
  app.post(`${base}/:id/activate`, async (request) => employees.activate(actorOf(request), idParam(request)));
}

export function categoryRoutes(app: FastifyInstance, { categories }: Services): void {
  const base = "/api/categories";
  app.get(base, async (request) => categories.list(request.query));
  app.get(`${base}/:id`, async (request) => categories.get(idParam(request)));
  app.post(base, async (request, reply) => created(reply, base, await categories.create(actorOf(request), request.body)));
  app.put(`${base}/:id`, async (request) => categories.update(actorOf(request), idParam(request), request.body));
  app.post(`${base}/:id/deactivate`, async (request) => categories.deactivate(actorOf(request), idParam(request)));
  app.post(`${base}/:id/activate`, async (request) => categories.activate(actorOf(request), idParam(request)));
}

export function claimRoutes(app: FastifyInstance, { claims }: Services): void {
  const base = "/api/claims";
  app.get(base, async (request) => claims.list(request.query));
  app.get(`${base}/:id`, async (request) => claims.get(idParam(request)));
  app.post(base, async (request, reply) => created(reply, base, await claims.create(actorOf(request), request.body)));
  app.put(`${base}/:id`, async (request) => claims.update(actorOf(request), idParam(request), request.body));
  app.delete(`${base}/:id`, async (request, reply) => {
    await claims.delete(actorOf(request), idParam(request));
    return reply.code(204).send();
  });

  app.post(`${base}/:id/lines`, async (request, reply) => {
    const claimId = idParam(request);
    return created(reply, `${base}/${claimId}/lines`, await claims.addLine(actorOf(request), claimId, request.body));
  });
  app.put(`${base}/:id/lines/:lineId`, async (request) =>
    claims.updateLine(actorOf(request), idParam(request), idParam(request, "lineId"), request.body),
  );
  app.delete(`${base}/:id/lines/:lineId`, async (request, reply) => {
    await claims.removeLine(actorOf(request), idParam(request), idParam(request, "lineId"));
    return reply.code(204).send();
  });

  app.get(`${base}/:id/policy-check`, async (request) => claims.checkPolicy(idParam(request)));
  app.post(`${base}/:id/submit`, async (request) => claims.submit(actorOf(request), idParam(request)));
  app.post(`${base}/:id/approve`, async (request) => claims.approve(actorOf(request), idParam(request), request.body));
  app.post(`${base}/:id/reject`, async (request) => claims.reject(actorOf(request), idParam(request), request.body));
  app.post(`${base}/:id/pay`, async (request) => claims.pay(actorOf(request), idParam(request), request.body));
}

export function reportRoutes(app: FastifyInstance, { reports }: Services): void {
  app.get("/api/reports/monthly-totals", async (request) => reports.monthlyTotals(request.query));
}
