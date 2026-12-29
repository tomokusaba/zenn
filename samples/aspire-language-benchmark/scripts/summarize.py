import csv
import json
import math
import re
import statistics
import sys
from collections import defaultdict
from pathlib import Path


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
    p95_index = max(0, math.ceil(count * 0.95) - 1)
    return {
        "test": path.stem,
        "samples": count,
        "errors": errors,
        "errorPercent": round(errors * 100.0 / count, 4),
        "throughputPerSecond": round(count / ((last - first) / 1000.0), 4),
        "latencyMeanMs": round(statistics.fmean(elapsed), 3),
        "latencyP95Ms": elapsed[p95_index],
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
    match = re.fullmatch(r"(.+)-(root|db-read)-measured-\d+", row["test"])
    if match is None:
        raise ValueError(f"Unexpected measured JTL name: {row['test']}")
    language, route = match.groups()
    groups[(language, "/" if route == "root" else "/db-read")].append(row)

aggregate = []
for (language, route), group in sorted(groups.items()):
    samples = sum(row["samples"] for row in group)
    errors = sum(row["errors"] for row in group)
    aggregate.append({
        "language": language,
        "path": route,
        "repetitions": len(group),
        "throughputMeanPerSecond": round(statistics.fmean(
            row["throughputPerSecond"] for row in group), 4),
        "latencyMeanMs": round(statistics.fmean(
            row["latencyMeanMs"] for row in group), 3),
        "latencyP95MeanMs": round(statistics.fmean(
            row["latencyP95Ms"] for row in group), 3),
        "latencyMaxMs": max(row["latencyMaxMs"] for row in group),
        "errors": errors,
        "errorPercent": round(errors * 100.0 / samples, 4),
    })
write_csv(root / "aggregate.csv", aggregate)
(root / "aggregate.json").write_text(json.dumps(aggregate, indent=2), encoding="utf-8")

lines = [
    "test,samples,errors,errorPercent,throughputPerSecond,latencyMeanMs,latencyP95Ms,latencyMaxMs"
]
lines.extend(",".join(str(row[key]) for key in row) for row in rows)
(root / "summary.txt").write_text("\n".join(lines) + "\n", encoding="utf-8")
aggregate_lines = [
    "language,path,repetitions,throughputMeanPerSecond,latencyMeanMs,"
    "latencyP95MeanMs,latencyMaxMs,errors,errorPercent"
]
aggregate_lines.extend(",".join(str(row[key]) for key in row) for row in aggregate)
(root / "aggregate.txt").write_text(
    "\n".join(aggregate_lines) + "\n", encoding="utf-8")
print((root / "aggregate.txt").read_text(encoding="utf-8"), end="")
