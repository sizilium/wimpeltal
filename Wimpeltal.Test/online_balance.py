"""Paired AI games with the actual online simulation, no user saves or network."""
import argparse
import concurrent.futures
import json
from pathlib import Path
import subprocess

FACES = ("Frollin", "Kallina", "KingRolph", "CountAldaba")
MAPS = ((3, "8667715887436237"), (4, "2345678123456781"), (5, "5164382163528174"))


def lineup(case, moderate=False):
    for i, name in enumerate(FACES):
        strength, supplies = 30, 20
        high = (i % 2 == 0) == case.endswith("a")
        if case.startswith("skill"):
            strength = 40 if high else (20 if moderate else 0)
        if case.startswith("supplies"):
            supplies = (25 if high else 15) if moderate else (40 if high else 0)
        yield f"{name}:{strength}:{supplies}"


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("dll", type=Path)
    parser.add_argument("out", type=Path)
    parser.add_argument("--dotnet", default="dotnet")
    parser.add_argument("--jobs", type=int, default=3)
    parser.add_argument("--seconds", type=int, default=1800)
    parser.add_argument("--moderate", action="store_true",
                        help="Compare displayed skill 50/100 and supplies 25/35 instead of extremes.")
    parser.add_argument("--seed-shift", type=int, choices=range(len(MAPS)), default=0,
                        help="Rotate fixed map seeds across sizes to separate size and starting position.")
    args = parser.parse_args()
    maps = [(n, MAPS[(i + args.seed_shift) % len(MAPS)][1]) for i, (n, _) in enumerate(MAPS)]
    args.out.mkdir(parents=True, exist_ok=False)

    def run(key):
        size, seed, case = key
        cmd = [args.dotnet, str(args.dll), "match", "--online", "--seed", seed,
               "--map-size", str(size), "--seconds", str(args.seconds), "--sample-seconds", "300",
               "--roster", ",".join(lineup(case, args.moderate)), "--json"]
        result = subprocess.run(cmd, capture_output=True, text=True, encoding="utf-8")
        if result.returncode:
            raise RuntimeError((key, result.stderr[-1000:]))
        match = json.loads(result.stdout)
        if match["engineErrors"] or not match["hash"] or (
                match["gameSeconds"] < args.seconds and match["winner"] is None):
            raise RuntimeError(f"Incomplete simulation {key}")
        (args.out / f"{size}-{case}.json").write_text(result.stdout, encoding="utf-8")
        print(size, case, match["gameSeconds"], match["winner"], match["hash"],
              [p["completedBuildings"] for p in match["players"]], flush=True)
        return match

    cases = [(n, seed, case) for n, seed in maps for case in
             ("baseline", "skill-a", "skill-b", "supplies-a", "supplies-b", "repeat")]
    with concurrent.futures.ThreadPoolExecutor(max_workers=args.jobs) as pool:
        games = dict(zip(cases, pool.map(run, cases)))
    for n, seed in maps:
        a, b = (games[n, seed, key] for key in ("baseline", "repeat"))
        for key in ("hash", "winner", "players", "samples", "aiStats"):
            if a[key] != b[key]:
                raise RuntimeError(f"Replay mismatch: map {n}, {key}")
    print("All three deterministic replays match.")


if __name__ == "__main__":
    main()
