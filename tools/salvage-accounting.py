"""Roll up salvage-ledger events in chronological order for one climb."""
import argparse
from collections import Counter, defaultdict
from pathlib import Path
import re

EVENT = re.compile(
    r"salvage-ledger item=(0x[0-9A-F]+) corpse=(0x[0-9A-F]+) "
    r"material=(\d+) work=([\d.]+) status=(\S+) reason=([^\r\n]+)"
)
COLUMNS = ("eligible", "collected", "salvaged", "retained", "dropped", "missed",
           "planned", "queued", "unconfirmed")
MATERIALS = {"34": "Peridot", "64": "Steel", "23": "Green Garnet", "35": "Red Garnet",
             "33": "Opal", "50": "Zircon", "4": "Linen", "49": "Yellow Topaz", "47": "White Sapphire"}


def reconcile(lines):
    latest = {}
    collected = set()
    for line in lines:
        if "salvage-ledger" not in line:
            continue
        match = EVENT.search(line)
        if not match:
            raise ValueError("Incomplete salvage-ledger line: " + line[:200])
        item, corpse, material, work, status, reason = match.groups()
        if status in ("collected", "queued", "retained", "salvaged", "dropped", "unconfirmed"):
            collected.add(item)
        latest[item] = (corpse, material, work, status, reason)
    totals = defaultdict(Counter)
    for item, (_, material, _, status, _) in latest.items():
        counts = totals[MATERIALS.get(material, material)]
        counts["eligible"] += 1
        counts["collected"] += int(item in collected)
        if status not in ("eligible", "collected"):
            counts[status] += 1
        else:
            counts["queued" if status == "collected" else "planned"] += 1
    return totals, latest


def read_logs(paths):
    for path in paths:
        with path.open(encoding="utf-8-sig", errors="replace") as stream:
            yield from stream


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("logs", type=Path, nargs="+")
    parser.add_argument("--items", action="store_true", help="include every item's last event")
    args = parser.parse_args()
    totals, latest = reconcile(read_logs(args.logs))
    if not latest:
        parser.error("No salvage-ledger entries. Coverage cannot be determined.")
    print("material", *COLUMNS, sep="\t")
    for material, counts in [*sorted(totals.items()), ("Total", sum(totals.values(), Counter()))]:
        print(material, *(counts[key] for key in COLUMNS), sep="\t")
    for item, (corpse, material, work, status, why) in latest.items():
        if args.items or status in ("missed", "dropped", "unconfirmed"):
            print(item, corpse, MATERIALS.get(material, material), work, status, why, sep="\t")


if __name__ == "__main__":
    main()
