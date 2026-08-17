#!/usr/bin/env python3
# Faithful Python port of the game's offline credit path, over the REAL job
# data, used 2026-08-17 to verify the "12h away gives ~2h of progress" report
# and to size patch 17's fix (UpdateJobsForPausedTime step ceiling 1000 ->
# 20000). Keep it: it reproduces the measurement without a Unity build.
#
#   python3 scripts/offline_sim.py        (needs unity-work/ checked out)
#
# Ported exactly from decompiled source -- per-function notes:
#   Main.UpdateJobsForPausedTime   step = max(0.5, gap/1000); random job order
#                                  per step; break when ALL jobs idle one pass
#   Job.DoJob (automated branch)   num = dt*rate*workerEffect; per-input clamp
#                                  vs the input's CAP; deduction clamps at 0;
#                                  output clamps at its cap
#   Job.CanAutomateJob             all-or-nothing full-step input check with a
#                                  0.999*cap clamp; workers>0; output-cap gate
#   ResourceCollection.SetResourceQuantity   quantity clamped to [0, cap]
#   Job.GetWorkerProductionEffect  1 + eff*(workers-1) for workers>1, else 1
#
# Measured result (5-seed avg, 12h, the mid-game loadout below): today's
# single-gulp 43s ticks produce ZERO Shells/Powder/Steel Bolts, 8% Cell, 20%
# Tanks, 69% end-chain ammo vs live; the 20000-step ceiling restores
# 0.9-1.1x of live for the same state. (Bins/Canister/Zinc scatter in every
# variant -- that's random-vs-fixed job ORDER contending for the tiny Heat
# pool, present in the original sim on Android too; not the step-size bug.)
import glob
import os
import random
import re
import sys
from collections import defaultdict

ROOT = os.path.join(os.path.dirname(__file__), '..')

AUTO = {'Heat', 'Tanks', 'Kilns', 'Fluid', 'Lead', 'Canister', 'Shells',
        'Powder', 'Large Caliber Rounds', 'Small Caliber Rounds',
        'Zinc', 'Cell', 'Steel', 'Bins', 'Steel Bolts'}
WORKERS = 2.0
HOURS = 12
SECS = HOURS * 3600
SEEDS = 5


def extract_jobs():
    files = sorted(glob.glob(os.path.join(ROOT, 'unity-work/Assets/Resources/items/*.asset')))
    if not files:
        sys.exit('no unity-work/Assets/Resources/items -- run unity_import.sh first')
    jobs = []
    for f in files:
        t = open(f, encoding='utf-8', errors='replace').read()

        def g(k, d=None):
            m = re.search(rf'^  {k}: ([\-\d.eE]+)$', t, re.M)
            return float(m.group(1)) if m else d

        name = re.search(r'^  name: (.*)$', t, re.M).group(1).strip()
        inputs = []
        mi = re.search(r'^  inputItems:\n((?:  - .*\n(?:    .*\n)*)*)', t, re.M)
        if mi and mi.group(1):
            for im in re.finditer(r'item: (\d+)[\s\S]*?quantity: ([\d.]+)', mi.group(1)):
                inputs.append((int(im.group(1)), float(im.group(2))))
        if int(g('isPrestigeJob', 0)) or int(g('isAdJob', 0)):
            continue
        jobs.append(dict(name=name, out=int(g('outputItem', 0)), cap=g('baseItemCap', 0),
                         rate=g('baseRate', 0), weff=g('baseWorkerEfficiency', 0),
                         inputs=inputs))
    return jobs


class J:
    def __init__(self, d):
        self.name, self.out, self.cap = d['name'], d['out'], d['cap']
        self.rate, self.weff_base = d['rate'], d['weff']
        self.inputs = d['inputs']
        self.auto = d['name'] in AUTO
        self.workers = WORKERS if self.auto else 0.0

    def weff(self):
        return 1.0 if self.workers <= 1 else 1.0 + self.weff_base * (self.workers - 1.0)


jobs = [J(d) for d in extract_jobs()]
caps = {}
for j in jobs:
    if j.out and j.cap:
        caps[j.out] = max(caps.get(j.out, 0), j.cap)
INF = float('inf')


def cap_of(r):
    return caps.get(r, INF)


def clamp_num(job, num, factor):
    num2 = 1.0
    for r, qty in job.inputs:
        c = cap_of(r)
        if c != INF:
            n3 = max(0.0, qty * num / c)
            if n3 > 1.0:
                num2 = min(num2, (1.0 / n3) * factor)
    return num * num2 if num2 < 1.0 else num


def can_automate(job, dt, q):
    num = clamp_num(job, dt * job.rate * job.weff(), 0.999)
    if any(q[r] < qty * num for r, qty in job.inputs):
        return False
    if job.workers <= 0:
        return False
    if q[job.out] >= cap_of(job.out):
        return False
    return True


def do_auto(job, dt, q, prod):
    if not can_automate(job, dt, q):
        return False
    num = clamp_num(job, dt * job.rate * job.weff(), 1.0)
    for r, qty in job.inputs:
        q[r] = max(0.0, q[r] - qty * num)
    q[job.out] = min(cap_of(job.out), q[job.out] + num)
    prod[job.name] += num
    return True


def credit(q, prod, seconds, step=None, rng=None):
    num = float(seconds)
    num3 = step or max(0.5, num / 1000.0)
    while num > 0.0:
        num4 = min(num3, num)
        idle = 0
        js = list(jobs)
        rng.shuffle(js)
        for job in js:
            if not (do_auto(job, num4, q, prod) if job.auto else False):
                idle += 1
        num -= num3
        if idle >= len(js):
            return 'break'
    return 'ran-out'


def live(q, prod, seconds, dt=0.5):
    t = 0.0
    while t < seconds:
        for job in jobs:
            if job.auto:
                do_auto(job, dt, q, prod)
        t += dt


def run(fn):
    agg = defaultdict(float)
    for s in range(SEEDS):
        rng = random.Random(99 + s)
        q = defaultdict(float, {r: c * 0.5 for r, c in caps.items()})
        prod = defaultdict(float)
        fn(q, prod, rng)
        for k, v in prod.items():
            agg[k] += v / SEEDS
    return agg


base = run(lambda q, p, r: live(q, p, SECS))
gulp = run(lambda q, p, r: credit(q, p, SECS, rng=r))
hourly = run(lambda q, p, r: [credit(q, p, 3600, rng=r) for _ in range(12)])
fixed = run(lambda q, p, r: credit(q, p, SECS, step=max(0.5, SECS / 20000.0), rng=r))

print(f"GROSS units produced in {HOURS}h (avg {SEEDS} seeds), ratio vs live:")
print(f"{'job':24s} {'LIVE':>10} {'GULP(1000)':>11} {'r':>5} {'12x1h':>9} {'r':>5} {'FIX(20000)':>11} {'r':>5}")
for k in sorted(base, key=lambda k: -base[k]):
    b = base[k]
    if b <= 0:
        continue
    print(f"{k:24s} {b:10.2f} {gulp[k]:11.2f} {gulp[k]/b:5.2f} "
          f"{hourly[k]:9.2f} {hourly[k]/b:5.2f} {fixed[k]:11.2f} {fixed[k]/b:5.2f}")
