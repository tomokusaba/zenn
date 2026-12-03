import asyncio
import logging
import os
from contextlib import asynccontextmanager
from typing import Any

import asyncpg
from fastapi import FastAPI, HTTPException
from opentelemetry import metrics, trace
from opentelemetry.exporter.otlp.proto.grpc._log_exporter import OTLPLogExporter
from opentelemetry.exporter.otlp.proto.grpc.metric_exporter import OTLPMetricExporter
from opentelemetry.exporter.otlp.proto.grpc.trace_exporter import OTLPSpanExporter
from opentelemetry.instrumentation.asyncpg import AsyncPGInstrumentor
from opentelemetry.instrumentation.fastapi import FastAPIInstrumentor
from opentelemetry.sdk._logs import LoggerProvider, LoggingHandler
from opentelemetry.sdk._logs.export import BatchLogRecordProcessor
from opentelemetry.sdk.metrics import MeterProvider
from opentelemetry.sdk.metrics.export import PeriodicExportingMetricReader
from opentelemetry.sdk.resources import Resource
from opentelemetry.sdk.trace import TracerProvider
from opentelemetry.sdk.trace.export import BatchSpanProcessor

from connection import connection_arguments_from_environment


class SanitizingLoggingHandler(LoggingHandler):
    def emit(self, record: logging.LogRecord) -> None:
        record.pathname = "<redacted>"
        record.filename = "<redacted>"
        super().emit(record)


def configure_telemetry() -> None:
    resource = Resource.create(
        {
            "service.name": os.getenv("OTEL_SERVICE_NAME", "python-api"),
            "service.version": "0.1.0",
        }
    )

    tracer_provider = TracerProvider(resource=resource)
    tracer_provider.add_span_processor(BatchSpanProcessor(OTLPSpanExporter()))
    trace.set_tracer_provider(tracer_provider)

    meter_provider = MeterProvider(
        resource=resource,
        metric_readers=[PeriodicExportingMetricReader(OTLPMetricExporter())],
    )
    metrics.set_meter_provider(meter_provider)

    logger_provider = LoggerProvider(resource=resource)
    logger_provider.add_log_record_processor(BatchLogRecordProcessor(OTLPLogExporter()))
    handler = SanitizingLoggingHandler(level=logging.INFO, logger_provider=logger_provider)
    logging.basicConfig(level=logging.INFO, handlers=[handler])
    AsyncPGInstrumentor().instrument()


configure_telemetry()
logger = logging.getLogger("aspire-polyglot.python-api")
meter = metrics.get_meter("aspire-polyglot.python-api")
data_requests = meter.create_counter(
    "python.data.requests",
    description="Number of PostgreSQL-backed requests handled by the Python API.",
)
tracer = trace.get_tracer("aspire-polyglot.python-api")


@asynccontextmanager
async def lifespan(app: FastAPI):
    connection_args = connection_arguments_from_environment(os.environ)
    attempts = int(os.getenv("DATABASE_CONNECT_ATTEMPTS", "1"))

    last_error: Exception | None = None
    for attempt in range(1, attempts + 1):
        try:
            app.state.pool = await asyncpg.create_pool(**connection_args, min_size=1)
            async with app.state.pool.acquire() as connection:
                await connection.execute(
                    """
                    CREATE TABLE IF NOT EXISTS request_records (
                        record_key TEXT PRIMARY KEY,
                        visit_count BIGINT NOT NULL DEFAULT 1,
                        updated_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
                    )
                    """
                )
            logger.info(
                "database connection established",
                extra={"attempt": attempt, "connection.keys": sorted(connection_args)},
            )
            break
        except (ConnectionError, OSError, asyncpg.PostgresError) as error:
            last_error = error
            logger.warning(
                "database connection failed",
                extra={"attempt": attempt, "max_attempts": attempts},
            )
            if attempt < attempts:
                await asyncio.sleep(1)
    else:
        raise RuntimeError("database did not become available") from last_error

    yield
    await app.state.pool.close()


app = FastAPI(lifespan=lifespan)
state = {"health_failure": False, "request_failure": False}
FastAPIInstrumentor.instrument_app(app)


@app.get("/health")
async def health() -> dict[str, str]:
    if state["health_failure"]:
        raise HTTPException(status_code=503, detail="intentional health failure")

    async with app.state.pool.acquire() as connection:
        await connection.fetchval("SELECT 1")
    return {"status": "ok"}


@app.get("/records/{record_key}")
async def get_record(record_key: str) -> dict[str, Any]:
    if state["request_failure"]:
        raise HTTPException(status_code=503, detail="intentional request failure")

    with tracer.start_as_current_span("postgres.upsert_record") as span:
        span.set_attribute("record.key.length", len(record_key))
        async with app.state.pool.acquire() as connection:
            row = await connection.fetchrow(
                """
                INSERT INTO request_records (record_key)
                VALUES ($1)
                ON CONFLICT (record_key)
                DO UPDATE SET visit_count = request_records.visit_count + 1,
                              updated_at = NOW()
                RETURNING record_key, visit_count
                """,
                record_key,
            )

    data_requests.add(1, {"backend": "postgresql"})
    logger.info(
        "record request completed",
        extra={"record.key": record_key, "visit.count": row["visit_count"]},
    )
    return {"key": row["record_key"], "visits": row["visit_count"]}


@app.get("/fail")
async def fail() -> dict[str, str]:
    logger.error("intentional Python API failure")
    raise HTTPException(status_code=500, detail="intentional Python API failure")


@app.post("/faults/health/{enabled}")
async def set_health_fault(enabled: bool) -> dict[str, bool]:
    state["health_failure"] = enabled
    logger.warning("health fault changed", extra={"fault.enabled": enabled})
    return {"enabled": enabled}


@app.post("/faults/requests/{enabled}")
async def set_request_fault(enabled: bool) -> dict[str, bool]:
    state["request_failure"] = enabled
    logger.warning("request fault changed", extra={"fault.enabled": enabled})
    return {"enabled": enabled}
