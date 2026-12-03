import assert from "node:assert/strict";
import test from "node:test";

import { resolveServiceEndpoint } from "../src/service-discovery";

test("prefers HTTPS Aspire endpoint", () => {
  const endpoint = resolveServiceEndpoint(
    {
      "services__catalog__http__0": "http://localhost:5000",
      "services__catalog__https__0": "https://localhost:5001",
    },
    "catalog",
  );

  assert.equal(endpoint, "https://localhost:5001");
});

test("reports a missing WithReference", () => {
  assert.throws(
    () => resolveServiceEndpoint({}, "catalog"),
    /WithReference\(catalog\)/,
  );
});
