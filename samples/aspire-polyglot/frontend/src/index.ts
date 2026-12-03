import { metrics, trace } from "@opentelemetry/api";
import express, { type NextFunction, type Request, type Response } from "express";
import pino from "pino";

import { resolveServiceEndpoint } from "./service-discovery";
import { logger } from "./telemetry";

const app = express();
const port = Number.parseInt(process.env.PORT ?? "8080", 10);
const consoleLogger = pino();
const tracer = trace.getTracer("aspire-polyglot.frontend");
const meter = metrics.getMeter("aspire-polyglot.frontend");
const requests = meter.createCounter("frontend.checkout.requests");

app.get("/health", (_request, response) => {
  response.json({ status: "ok" });
});

app.get(
  "/checkout/:key",
  async (request: Request<{ key: string }>, response: Response, next: NextFunction) => {
    try {
      requests.add(1);
      const endpoint = resolveServiceEndpoint(process.env, "dotnet-api");
      const url = `${endpoint}/checkout/${encodeURIComponent(request.params.key)}`;

      const body = await tracer.startActiveSpan(
        "checkout.downstream",
        async (span) => {
          try {
            const downstream = await fetch(url);
            const json: unknown = await downstream.json();
            if (!downstream.ok) {
              throw new Error(`Downstream API returned ${downstream.status}`);
            }
            span.setAttribute("http.response.status_code", downstream.status);
            return json;
          } finally {
            span.end();
          }
        },
      );

      const message = {
        keyLength: request.params.key.length,
        traceId: trace.getActiveSpan()?.spanContext().traceId,
      };
      consoleLogger.info(message, "checkout completed");
      logger.emit({
        body: "checkout completed",
        attributes: message,
      });
      response.json(body);
    } catch (error) {
      next(error);
    }
  },
);

app.use((error: Error, _request: Request, response: Response, _next: NextFunction) => {
  consoleLogger.error({ error: error.message }, "checkout failed");
  response.status(502).json({ error: "downstream request failed" });
});

app.listen(port, "0.0.0.0", () => {
  consoleLogger.info({ port }, "frontend listening");
});
