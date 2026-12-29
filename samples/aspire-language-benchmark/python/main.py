import os

import psycopg
from fastapi import FastAPI
from fastapi.responses import PlainTextResponse
from opentelemetry import trace
from opentelemetry.exporter.otlp.proto.grpc.trace_exporter import OTLPSpanExporter
from opentelemetry.instrumentation.asgi import OpenTelemetryMiddleware
from opentelemetry.sdk.resources import Resource
from opentelemetry.sdk.trace import TracerProvider
from opentelemetry.sdk.trace.export import BatchSpanProcessor

resource = Resource.create({"service.name": "python"})
provider = TracerProvider(resource=resource)
provider.add_span_processor(BatchSpanProcessor(OTLPSpanExporter()))
trace.set_tracer_provider(provider)

app = FastAPI()
app.add_middleware(OpenTelemetryMiddleware)
connection_string_raw = os.environ["ConnectionStrings__benchmarkdb"]


def connection_options(value: str) -> dict[str, str]:
    if value.startswith("postgres"):
        return {"conninfo": value}
    options = {}
    for item in value.split(";"):
        if "=" in item:
            key, setting = item.split("=", 1)
            options[{
                "Host": "host",
                "Port": "port",
                "Username": "user",
                "Password": "password",
                "Database": "dbname",
            }[key]] = setting
    return options


connection_options_value = connection_options(connection_string_raw)


@app.get("/", response_class=PlainTextResponse)
def root() -> str:
    return "Hello World!"


@app.get("/health", response_class=PlainTextResponse)
def health() -> str:
    return "ok"


@app.get("/db-read", response_class=PlainTextResponse)
def db_read() -> str:
    connection = (
        psycopg.connect(connection_options_value["conninfo"])
        if "conninfo" in connection_options_value
        else psycopg.connect(**connection_options_value)
    )
    with connection:
        with connection.cursor() as cursor:
            cursor.execute("SELECT 'Hello World!'::text")
            return str(cursor.fetchone()[0])
