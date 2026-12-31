"""Mirrored skill trials. All seats receive the same stock (20 internally, 30 displayed)."""
import argparse
import concurrent.futures
import json
import statistics
import subprocess
from pathlib import Path
from online_balance import MAPS, FACES


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("dll")
    p.add_argument("out", type=Path)
    p.add_argument("--dotnet", default="dotnet")
    p.add_argument("--jobs", type=int, default=4)
    p.add_argument("--seconds", type=int, default=7200)
    p.add_argument("--low", type=int, default=20, choices=range(40))
    p.add_argument("--high", type=int, default=40, choices=range(1, 41))
    p.add_argument("--rotations", type=int, choices=(1, 2, 3), default=3)
    p.add_argument("--validation", action="store_true",
                   help="Use three additional seeds outside the original balance sweep.")
    args = p.parse_args()
    maps = ((3, "4286735245436261"), (4, "3137564431228565"),
            (5, "6541452388177523")) if args.validation else MAPS
    if args.high <= args.low:
        p.error("high must exceed low")
    args.out.mkdir(parents=True, exist_ok=False)

    def run(case):
        size, seed, side = case
        roster = ",".join(f"{face}:{args.high if i % 2 == side else args.low}:20"
                          for i, face in enumerate(FACES))
        result = subprocess.run([args.dotnet, args.dll, "match", "--online", "--seed", seed,
            "--map-size", str(size), "--seconds", str(args.seconds), "--sample-seconds", "300",
            "--roster", roster, "--json"], check=True, text=True, capture_output=True, encoding="utf8")
        m = json.loads(result.stdout)
        if any(seat["supplies"] != 20 or seat["intelligence"] != (args.high if i % 2 == side else args.low)
               for i, seat in enumerate(m["configuredRoster"])):
            raise RuntimeError(f"Wrong player setup {case}")
        if m["engineErrors"] or not m["hash"] or (m["gameSeconds"] < args.seconds and m["winner"] is None):
            raise RuntimeError(case)
        (args.out / f"{size}-{seed}-{side}.json").write_text(result.stdout, encoding="utf8")
        return m

    cases = [(n, maps[(i + shift) % 3][1], side) for shift in range(args.rotations)
             for i, (n, _) in enumerate(maps) for side in (0, 1)]
    with concurrent.futures.ThreadPoolExecutor(max_workers=args.jobs) as pool:
        matches = list(pool.map(run, cases))
    for high in (False, True):
        group = [(p, m["aiStats"][i]) for (_, _, side), m in zip(cases, matches)
                 for i, p in enumerate(m["players"]) if (i % 2 == side) == high]
        print(args.high if high else args.low, len(group), sum(p["hasCastle"] for p, _ in group),
              {k: round(statistics.mean(p[k] for p, _ in group), 1)
               for k in ("completedBuildings", "militaryScore", "landArea", "score")},
              {k: sum(a[k] for _, a in group) for k in ("attacksIssued", "conquests")})


if __name__ == "__main__":
    main()
