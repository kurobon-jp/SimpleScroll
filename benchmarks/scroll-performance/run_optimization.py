"""Repeat the optimization comparison in the same isolated project, without CPU contention.

Requires Temp/scroll-performance/before-optimization-runtime from the measured prior runtime.
Original before/after hashes are in optimization-manifest.json. Never touches application Assets.
"""
import json
import os
import shutil
import subprocess
from pathlib import Path

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
WORK = ROOT / 'Temp/scroll-performance'
PROJECT = WORK / 'current'
UNITY = Path(os.environ['LOCALAPPDATA']) / 'Unity/bin/unity.exe'
HARNESS = '#define BENCH_CURRENT\n' + (HERE / 'ScrollPerformanceComparison.cs').read_text(encoding='utf-8-sig')


def select(variant):
    source = WORK / 'before-optimization-runtime' if variant == 'before' else ROOT / 'Assets/Runtime'
    shutil.copytree(source, PROJECT / 'Assets/Runtime', dirs_exist_ok=True)
    base = PROJECT / 'Assets/Runtime/BaseScroll.cs'
    text = base.read_text(encoding='utf-8-sig')
    if variant == 'after':
        needle = 'Scroller.Update(Time.unscaledDeltaTime)'
        assert text.count(needle) == 1
        text = text.replace(needle, 'Scroller.Update(1f / 60f)')
    base.write_bytes(text.encode('utf-8'))
    (PROJECT / 'Assets/Benchmarks/ScrollPerformanceComparison.cs').write_bytes(HARNESS.encode('utf-8'))


def run(variant, suffix, method='Compare', allocation=False):
    select(variant)
    label = f'optimization-{variant}-{suffix}'
    env = dict(os.environ, SIMPLESCROLL_BENCH_OUTPUT=str(HERE / f'{label}.json'),
               SIMPLESCROLL_BENCH_ALLOC='1' if allocation else '0')
    args = [str(UNITY), 'test', str(PROJECT), '--mode', 'PlayMode',
            '--filter', f'ScrollPerformanceComparison.{method}', '--output', str(WORK / f'{label}.xml'),
            '--timeout', '300', '--format', 'json', '--', '-nographics']
    with (WORK / f'{label}-runner.log').open('w', encoding='utf-8') as log:
        subprocess.run(args, env=env, cwd=ROOT, stdout=log, stderr=subprocess.STDOUT, check=True)
    print(f'{label}: passed', flush=True)


try:
    for variant, suffix in [('before', 'a'), ('after', 'a'), ('after', 'b'), ('before', 'b')]:
        run(variant, suffix)
    for variant in ['before', 'after']:
        run(variant, 'allocations', allocation=True)
        run(variant, 'request', method='RequestOverhead')
finally:
    select('after')
