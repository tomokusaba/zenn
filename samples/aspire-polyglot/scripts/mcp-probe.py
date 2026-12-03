import json
import subprocess
import threading
from typing import Any


def main() -> None:
    process = subprocess.Popen(
        ["aspire", "agent", "mcp", "--nologo", "--non-interactive"],
        stdin=subprocess.PIPE,
        stdout=subprocess.PIPE,
        stderr=subprocess.PIPE,
        text=True,
        encoding="utf-8",
        bufsize=1,
    )
    if process.stdin is None or process.stdout is None or process.stderr is None:
        raise RuntimeError("failed to open Aspire MCP pipes")

    stderr_lines: list[str] = []
    reader = threading.Thread(
        target=lambda: stderr_lines.extend(process.stderr),
        daemon=True,
    )
    reader.start()

    request_id = 0

    def send(method: str, params: dict[str, Any] | None = None) -> int | None:
        nonlocal request_id
        message: dict[str, Any] = {"jsonrpc": "2.0", "method": method}
        if params is not None:
            message["params"] = params
        if method != "notifications/initialized":
            request_id += 1
            message["id"] = request_id
        process.stdin.write(json.dumps(message) + "\n")
        process.stdin.flush()
        return message.get("id")

    def receive(expected_id: int) -> dict[str, Any]:
        while True:
            line = process.stdout.readline()
            if not line:
                raise RuntimeError(
                    "Aspire MCP ended before response: " + "".join(stderr_lines[-20:])
                )
            message = json.loads(line)
            if message.get("id") == expected_id:
                return message

    initialize_id = send(
        "initialize",
        {
            "protocolVersion": "2025-06-18",
            "capabilities": {},
            "clientInfo": {
                "name": "aspire-polyglot-probe",
                "version": "0.1.0",
            },
        },
    )
    initialize = receive(int(initialize_id))
    if "error" in initialize:
        raise RuntimeError(f"initialize failed: {initialize['error']}")

    send("notifications/initialized")
    tools_id = send("tools/list")
    tools = receive(int(tools_id))
    if "error" in tools:
        raise RuntimeError(f"tools/list failed: {tools['error']}")

    tool_list = tools["result"]["tools"]
    print(
        json.dumps(
            [
                {
                    "name": tool["name"],
                    "inputSchema": tool.get("inputSchema"),
                }
                for tool in tool_list
            ],
            indent=2,
        )
    )

    calls = [
        ("list_resources", {}),
        ("list_console_logs", {"resourceName": "python-api"}),
        ("list_structured_logs", {"resourceName": "python-api"}),
        ("list_traces", {"resourceName": "python-api"}),
        (
            "execute_resource_command",
            {
                "resourceName": "frontend",
                "commandName": "frontend-http-http-get-/checkout/resource-command",
                "arguments": {},
            },
        ),
        ("list_integrations", {}),
    ]
    available = {tool["name"] for tool in tool_list}
    for name, arguments in calls:
        if name not in available:
            print(json.dumps({"tool": name, "result": "not-exposed"}))
            continue
        call_id = send("tools/call", {"name": name, "arguments": arguments})
        response = receive(int(call_id))
        print(json.dumps({"tool": name, "response": response}, indent=2))

    process.terminate()
    process.wait(timeout=10)


if __name__ == "__main__":
    main()
