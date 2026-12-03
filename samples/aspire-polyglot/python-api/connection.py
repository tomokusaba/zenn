from collections.abc import Mapping
from typing import Any


def parse_connection_string(value: str) -> dict[str, Any]:
    values: dict[str, str] = {}
    for item in value.split(";"):
        if not item.strip() or "=" not in item:
            continue
        key, raw_value = item.split("=", 1)
        values[key.strip().lower()] = raw_value.strip()

    required = ("host", "username", "password", "database")
    missing = [key for key in required if key not in values]
    if missing:
        raise ValueError(f"connection string is missing required keys: {missing}")

    return {
        "host": values["host"],
        "port": int(values.get("port", "5432")),
        "user": values["username"],
        "password": values["password"],
        "database": values["database"],
    }


def connection_arguments_from_environment(
    environment: Mapping[str, str],
) -> dict[str, Any]:
    if connection_string := environment.get("ConnectionStrings__polyglot"):
        return parse_connection_string(connection_string)

    password_file = environment.get("POSTGRES_PASSWORD_FILE")
    if not password_file:
        raise ValueError("POSTGRES_PASSWORD_FILE is required in Compose mode")

    with open(password_file, encoding="utf-8") as secret:
        password = secret.read().strip()

    return {
        "host": environment.get("POSTGRES_HOST", "postgres"),
        "port": int(environment.get("POSTGRES_PORT", "5432")),
        "user": environment.get("POSTGRES_USER", "postgres"),
        "password": password,
        "database": environment.get("POSTGRES_DB", "polyglot"),
    }
