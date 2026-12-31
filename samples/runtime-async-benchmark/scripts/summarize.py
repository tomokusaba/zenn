import csv
import json
import math
import re
import statistics
import sys
from collections import defaultdict
from pathlib import Path


ROUTE_MAP = {
    "root": "/",
    "file-read": "/file-read",
    "async-fastpath": "/async-fastpath",
    "async-suspend": "/async-suspend",
    "db-read": "/db-read",
    "db-multi": "/db-multi",
}


def percentile(sorted_values: list[int], ratio: float) -> int:
    index = max(0, math.ceil(len(sorted_values) * ratio) - 1)
    return sorted_values[index]


def summarize_jtl(path: Path) -> dict:
    count = errors = 0
    elapsed = []
    first = last = None
    with path.open(encoding="utf-8", newline="") as stream:
        for sample in csv.DictReader(stream):
            count += 1
            timestamp = int(sample["timeStamp"])
            first = timestamp if first is None else min(first, timestamp)
            last = timestamp if last is None else max(last, timestamp)
            value = int(sample["elapsed"])
            elapsed.append(value)
            errors += sample["success"].lower() != "true"
    if count == 0 or first is None or last is None or last <= first:
        raise ValueError(f"{path.name} contains no measurable samples")
    elapsed.sort()
    return {
        "test": path.stem,
        "samples": count,
        "errors": errors,
        "errorPercent": round(errors * 100.0 / count, 4),
        "throughputPerSecond": round(count / ((last - first) / 1000.0), 4),
        "latencyMeanMs": round(statistics.fmean(elapsed), 3),
        "latencyP50Ms": percentile(elapsed, 0.50),
        "latencyP95Ms": percentile(elapsed, 0.95),
        "latencyP99Ms": percentile(elapsed, 0.99),
        "latencyMaxMs": elapsed[-1],
    }


def write_csv(path: Path, rows: list[dict]) -> None:
    with path.open("w", encoding="utf-8", newline="") as stream:
        writer = csv.DictWriter(stream, fieldnames=rows[0].keys())
        writer.writeheader()
        writer.writerows(rows)


root = Path(sys.argv[1]).resolve()
rows = [summarize_jtl(path) for path in sorted(root.glob("*-measured-*.jtl"))]
if not rows:
    raise ValueError(f"No measured JTL files in {root}")
write_csv(root / "summary.csv", rows)
(root / "summary.json").write_text(json.dumps(rows, indent=2), encoding="utf-8")

groups = defaultdict(list)
for row in rows:
    match = re.fullmatch(r"(runtime-async-(?:off|on))-(.+)-measured-\d+", row["test"])
    if match is None:
        raise ValueError(f"Unexpected measured JTL name: {row['test']}")
    target, route_slug = match.groups()
    if route_slug not in ROUTE_MAP:
        raise ValueError(f"Unexpected route slug: {route_slug}")
    groups[(target, ROUTE_MAP[route_slug])].append(row)

aggregate = []
for (target, route), group in sorted(groups.items()):
    samples = sum(row["samples"] for row in group)
    errors = sum(row["errors"] for row in group)
    aggregate.append({
        "target": target,
        "path": route,
        "repetitions": len(group),
        "samples": samples,
        "throughputMeanPerSecond": round(statistics.fmean(
            row["throughputPerSecond"] for row in group), 2),
        "latencyMeanMs": round(statistics.fmean(
            row["latencyMeanMs"] for row in group), 3),
        "latencyP50MeanMs": round(statistics.fmean(
            row["latencyP50Ms"] for row in group), 3),
        "latencyP95MeanMs": round(statistics.fmean(
            row["latencyP95Ms"] for row in group), 3),
        "latencyP99MeanMs": round(statistics.fmean(
            row["latencyP99Ms"] for row in group), 3),
        "latencyMaxMs": max(row["latencyMaxMs"] for row in group),
        "errors": errors,
        "errorPercent": round(errors * 100.0 / samples, 4),
    })

write_csv(root / "aggregate.csv", aggregate)
(root / "aggregate.json").write_text(json.dumps(aggregate, indent=2), encoding="utf-8")

by_route = defaultdict(dict)
for item in aggregate:
    by_route[item["path"]][item["target"]] = item

comparison = []
for route in ["/", "/file-read", "/async-fastpath", "/async-suspend", "/db-read", "/db-multi"]:
    off = by_route[route].get("runtime-async-off")
    on = by_route[route].get("runtime-async-on")
    if off and on:
        tp_diff_pct = round((on["throughputMeanPerSecond"] - off["throughputMeanPerSecond"]) * 100.0 / off["throughputMeanPerSecond"], 2)
        lat_diff_pct = round((on["latencyMeanMs"] - off["latencyMeanMs"]) * 100.0 / off["latencyMeanMs"], 2)
        comparison.append({
            "path": route,
            "offThroughput": off["throughputMeanPerSecond"],
            "onThroughput": on["throughputMeanPerSecond"],
            "throughputDiffPercent": tp_diff_pct,
            "offLatencyMeanMs": off["latencyMeanMs"],
            "onLatencyMeanMs": on["latencyMeanMs"],
            "latencyMeanDiffPercent": lat_diff_pct,
            "offLatencyP95Ms": off["latencyP95MeanMs"],
            "onLatencyP95Ms": on["latencyP95MeanMs"],
        })

if comparison:
    write_csv(root / "comparison.csv", comparison)
    (root / "comparison.json").write_text(json.dumps(comparison, indent=2), encoding="utf-8")

lines = [
    "target,path,repetitions,samples,throughputMeanPerSecond,latencyMeanMs,latencyP50MeanMs,latencyP95MeanMs,latencyP99MeanMs,latencyMaxMs,errors,errorPercent"
]
lines.extend(",".join(str(row[key]) for key in row) for row in aggregate)
(root / "aggregate.txt").write_text("\n".join(lines) + "\n", encoding="utf-8")
print((root / "aggregate.txt").read_text(encoding="utf-8"), end="")
