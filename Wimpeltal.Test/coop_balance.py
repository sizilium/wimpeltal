"""Paired online co-op simulations with active local proxy players, no server profiles."""
import argparse
from concurrent.futures import ThreadPoolExecutor
import json
import os
from pathlib import Path
import subprocess

seeds = ["8667715887436237","3275146268173542","6352817438172653","5137824534627781",
         "7685213481662714","4225861775163827","2174156438251647","4128367285471723"]
# Repeat the opening on the same map and positions at different skills. Swap
# the two proxy roles in the second set and reserve new maps for validation.
cases = [(0,2,5,0,(40,40)),(0,2,5,0,(20,20)),(0,2,5,0,(6,6)),
         (1,3,6,0,(40,40,40)),(1,3,6,0,(6,20,40)),(1,3,6,0,(6,6,6)),
         (2,2,6,1,(40,40)),(2,2,6,1,(20,20)),(2,2,6,1,(6,6)),
         (3,2,5,0,(40,40)),(4,3,6,1,(40,40,40)),(5,3,6,0,(40,20,6)),
         (6,2,5,1,(40,40)),(7,3,6,0,(40,40,40)),(0,2,5,1,(40,40)),(1,3,6,1,(40,40,40)),
         (0,2,5,2,(40,40)),(0,2,5,2,(20,20)),(0,2,5,2,(6,6)),(1,3,6,3,(40,40,40)),
         (3,2,5,3,(40,40)),(4,3,6,4,(40,40,40)),(5,3,6,3,(6,20,40)),(7,3,6,4,(40,40,40))]

# Matched 3v3 / 4v4 maps. Both sides play at 75 with equal supplies.
# Repeat with an alternate seat assignment and with close starts, plus
# two different computer skill settings on the same giant map.
cases.extend((seed,n,n+3,swap,(30,)*n)
             for seed,swap in [(0,0),(1,0),(2,1),(3,1)] for n in (3,4))
cases.extend([(0,4,7,0,(10,)*4),(0,4,7,0,(40,)*4),
              (1,4,7,4,(30,)*4),(2,4,7,5,(30,)*4)])
def run(k):
    index,n,size,swap,skills = cases[k]
    spec = ','.join(map(str,[seeds[index],n,size,a.rules,a.minutes,swap,*skills]))
    base = a.out/f'run-{k:02}'
    data = base.with_suffix('.jsonl')
    env = dict(os.environ,WIMPELTAL_COOP_LOG=str(data.resolve()),WIMPELTAL_COOP_RUN=spec)
    with base.with_suffix('.log').open('x', encoding='utf8') as log:
        log.write(spec+'\n')
        log.flush()
        subprocess.run([a.dotnet,'vstest',a.dll,'--Tests:CoopBalance.ActiveTeammates'],
                       env=env, stdout=log, stderr=subprocess.STDOUT,check=True)
    rows = list(map(json.loads,data.read_text(encoding='utf8').splitlines()))
    ai = rows[-1]['players'][n:]
    print(k,skills,'minutes',rows[-1]['t']//60,'winner',rows[-1]['winner'],
          'shops',sum(x['shops'] for x in ai),'delivered',sum(x['TradeDelivered'] for x in ai),
          'back',sum(x['ReturnDelivered'] for x in ai),
          'land',sum(x['LandArea'] for x in ai),'attacks',sum(x['AttacksIssued'] for x in ai),flush=True)

if __name__ == '__main__':
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument('dll',type=Path)
    p.add_argument('out',type=Path)
    p.add_argument('--dotnet',default='dotnet')
    p.add_argument('--rules',type=int,choices=[11,12,13,14],default=14)
    p.add_argument('--minutes',type=int,default=180)
    p.add_argument('--jobs',type=int,default=3)
    p.add_argument('--cases',nargs='+',type=int,default=None)
    a=p.parse_args()
    if a.cases is None: a.cases=range(len(cases) if a.rules>=14 else 24)
    a.out.mkdir(parents=True,exist_ok=False)
    with ThreadPoolExecutor(max_workers=a.jobs) as pool:
        list(pool.map(run,a.cases))
