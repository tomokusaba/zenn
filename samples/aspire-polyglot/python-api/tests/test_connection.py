import pytest

from connection import connection_arguments_from_environment, parse_connection_string


def test_parses_aspire_postgres_connection_string() -> None:
    result = parse_connection_string(
        "Host=localhost;Port=54329;Username=postgres;Password=***;Database=polyglot"
    )

    assert result == {
        "host": "localhost",
        "port": 54329,
        "user": "postgres",
        "password": "***",
        "database": "polyglot",
    }


def test_rejects_connection_string_without_required_key() -> None:
    with pytest.raises(ValueError, match="password"):
        parse_connection_string("Host=localhost;Username=postgres;Database=polyglot")


def test_reads_compose_password_from_secret_file(tmp_path) -> None:
    secret = tmp_path / "postgres_password"
    secret.write_text("compose-secret\n", encoding="utf-8")

    result = connection_arguments_from_environment(
        {
            "POSTGRES_PASSWORD_FILE": str(secret),
            "POSTGRES_HOST": "postgres",
            "POSTGRES_PORT": "5432",
            "POSTGRES_USER": "postgres",
            "POSTGRES_DB": "polyglot",
        }
    )

    assert result["password"] == "compose-secret"
