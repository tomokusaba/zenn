import csv
import json
import statistics
import sys
from collections import defaultdict
from io import StringIO
from pathlib import Path


root = Path(sys.argv[1]).resolve()
rows = []
for path in sorted(root.glob("*.txt")):
    if path.name == "metadata-check.txt":
        continue
    lines = path.read_text(encoding="utf-8").splitlines()
    mode = next((line.split("=", 1)[1] for line in lines if line.startswith("mode=")), None)
    header_index = next((i for i, line in enumerate(lines) if line.startswith("case,")), None)
    if mode is None or header_index is None:
        raise ValueError(f"Missing benchmark header in {path.name}")
    for row in csv.DictReader(StringIO("\n".join(lines[header_index:]))):
        if (
            row["case"] not in {
                "synchronous-baseline",
                "async-no-suspension",
                "completed-task",
                "completed-value-task",
                "task-yield",
                "thread-pool",
                "task-completion-source",
                "async-chain",
            }
            or not row["repetition"]
        ):
            continue
        rows.append({
            "mode": mode,
            "source": path.name,
            "case": row["case"],
            "repetition": int(row["repetition"]),
            "iterations": int(row["iterations"]),
            "elapsedMs": float(row["elapsedMs"]),
            "timePerOperationNs": float(row["timePerOperationNs"]),
            "throughputOpsPerSecond": float(row["throughputOpsPerSecond"]),
            "allocatedBytes": int(row["allocatedBytes"]),
            "bytesPerOperation": float(row["bytesPerOperation"]),
            "gen0": int(row["gen0"]),
        })

if not rows:
    raise ValueError(f"No measurement rows found in {root}")


def mean(rows: list[dict], key: str) -> float:
    return statistics.fmean(row[key] for row in rows)


def median(rows: list[dict], key: str) -> float:
    return statistics.median(row[key] for row in rows)


fields = list(rows[0])
with (root / "summary.csv").open("w", encoding="utf-8", newline="") as stream:
    writer = csv.DictWriter(stream, fieldnames=fields)
    writer.writeheader()
    writer.writerows(rows)

by_group = defaultdict(list)
for row in rows:
    by_group[(row["mode"], row["case"])].append(row)

aggregate = []
for (mode, case), group in sorted(by_group.items()):
    aggregate.append({
        "mode": mode,
        "case": case,
        "repetitions": len(group),
        "iterations": group[0]["iterations"],
        "timePerOperationMeanNs": round(mean(group, "timePerOperationNs"), 4),
        "timePerOperationMedianNs": round(median(group, "timePerOperationNs"), 4),
        "throughputMeanOpsPerSecond": round(mean(group, "throughputOpsPerSecond"), 2),
        "throughputMedianOpsPerSecond": round(median(group, "throughputOpsPerSecond"), 2),
        "bytesPerOperationMean": round(mean(group, "bytesPerOperation"), 4),
        "bytesPerOperationMedian": round(median(group, "bytesPerOperation"), 4),
        "gen0Total": sum(row["gen0"] for row in group),
    })

with (root / "aggregate.csv").open("w", encoding="utf-8", newline="") as stream:
    writer = csv.DictWriter(stream, fieldnames=list(aggregate[0]))
    writer.writeheader()
    writer.writerows(aggregate)
(root / "aggregate.json").write_text(json.dumps(aggregate, indent=2), encoding="utf-8")

by_case = defaultdict(dict)
for item in aggregate:
    by_case[item["case"]][item["mode"]] = item

comparison = []
for case, values in sorted(by_case.items()):
    legacy = values["legacy"]
    runtime_async = values["runtime-async"]
    allocation_reduction = (
        0.0
        if legacy["bytesPerOperationMean"] == 0
        else (1.0 - runtime_async["bytesPerOperationMean"] / legacy["bytesPerOperationMean"]) * 100.0
    )
    comparison.append({
        "case": case,
        "legacyTimeMeanNs": legacy["timePerOperationMeanNs"],
        "runtimeAsyncTimeMeanNs": runtime_async["timePerOperationMeanNs"],
        "timeRatio": round(legacy["timePerOperationMeanNs"] / runtime_async["timePerOperationMeanNs"], 2),
        "throughputRatio": round(runtime_async["throughputMeanOpsPerSecond"] / legacy["throughputMeanOpsPerSecond"], 2),
        "legacyBytesPerOperation": legacy["bytesPerOperationMean"],
        "runtimeAsyncBytesPerOperation": runtime_async["bytesPerOperationMean"],
        "allocationReductionPercent": round(allocation_reduction, 2),
    })

with (root / "comparison.csv").open("w", encoding="utf-8", newline="") as stream:
    writer = csv.DictWriter(stream, fieldnames=list(comparison[0]))
    writer.writeheader()
    writer.writerows(comparison)
(root / "comparison.json").write_text(json.dumps(comparison, indent=2), encoding="utf-8")

print((root / "comparison.csv").read_text(encoding="utf-8"), end="")
