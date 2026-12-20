"""Summarize before/after optimization CPU and separately measured GC.Alloc events."""
import csv
import difflib
import json
import statistics as stats
import xml.etree.ElementTree as ET
from pathlib import Path

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
METRICS = ['usPerOperation', 'framesPerOperation', 'createdPerOperation', 'bindsPerOperation']


def key(row):
    return tuple(row[name] for name in ('component', 'count', 'axis', 'scenario'))


def load(label):
    return json.loads((HERE / f'optimization-{label}.json').read_text())


data = {}
allocations = {}
for variant in ['before', 'after']:
    data[variant] = {}
    allocations[variant] = {key(row): row['allocationEventsPerOperation'] for row in load(f'{variant}-allocations')['rows']}
    for run in ['a', 'b']:
        for row in load(f'{variant}-{run}')['rows']:
            values = data[variant].setdefault(key(row), {metric: [] for metric in METRICS})
            for metric in METRICS:
                values[metric].extend(row[metric])
            values['retainedCells'] = row['retainedCells']
            values['indicatorInstances'] = row['indicatorInstances']

rows = []
for row_key in sorted(data['before']):
    row = dict(zip(('component', 'count', 'axis', 'scenario'), row_key))
    for variant in ['before', 'after']:
        values = data[variant][row_key]
        for metric in METRICS:
            row[f'{variant}_{metric}'] = stats.median(values[metric])
        q1, _, q3 = stats.quantiles(values['usPerOperation'], n=4)
        row[f'{variant}_time_q1'] = q1
        row[f'{variant}_time_q3'] = q3
        row[f'{variant}_retainedCells'] = values['retainedCells']
        row[f'{variant}_indicatorInstances'] = values['indicatorInstances']
        row[f'{variant}_allocationEventsPerOperation'] = allocations[variant].get(row_key, '')
    row['time_delta_us'] = row['after_usPerOperation'] - row['before_usPerOperation']
    row['time_delta_percent'] = 100 * row['time_delta_us'] / row['before_usPerOperation']
    rows.append(row)

with (HERE / 'optimization-comparison.csv').open('w', newline='', encoding='utf-8-sig') as output:
    writer = csv.DictWriter(output, fieldnames=list(rows[0]))
    writer.writeheader()
    writer.writerows(rows)

request_rows = {}
for variant in ['before', 'after']:
    for row in load(f'{variant}-request')['rows']:
        request_rows.setdefault(row['component'], {})[f'{variant}_{row["scenario"]}_us'] = stats.median(row['usPerOperation'])

steady_scenarios = ['idle', 'drag_update', 'immediate_move', 'refresh_keep', 'refresh_rebind']
matched_cells = all(row['before_retainedCells'] == row['after_retainedCells'] for row in rows)
matched_binds = all(row['before_bindsPerOperation'] == row['after_bindsPerOperation'] for row in rows if row['scenario'] in steady_scenarios)
tests = {p.stem: ET.parse(p).getroot().attrib for p in (ROOT / 'Temp/scroll-performance').glob('optimized-*.xml')}
summary = {
    'cpu_samples': '14 batch samples per scenario; order before,after,after,before',
    'environment': {k: load('after-a')[k] for k in ['cpu', 'unity', 'os', 'profilerEnabled']},
    'limitations': 'Editor Mono CPU microbenchmark, fake RectTransform cells, excludes rendering/GPU and caller await allocations. Byte counter unsupported; report allocation EVENT COUNTS only.',
    'validation': {
        'matched_cells_all_scenarios': matched_cells,
        'matched_steady_bind_counts': matched_binds,
        'tests': tests,
        'benchmarks': {p.stem: ET.parse(p).getroot().get('result') for p in (ROOT / 'Temp/scroll-performance').glob('optimization-*.xml')},
    },
    'indicator_refresh_1000': [row for row in rows if row['count'] == 1000 and row['scenario'].startswith('indicator_refresh')],
    'async_request_start_stop': request_rows,
    'async_allocations': [row for row in rows if row['count'] == 10000 and row['axis'] == 1 and row['scenario'] == 'async_move_complete'],
}
assert matched_cells and matched_binds
(HERE / 'optimization-summary.json').write_text(json.dumps(summary, indent=2), encoding='utf-8')

patch = []
for filename in ['BaseScroll.cs', 'CarouselScroll.cs']:
    before = (ROOT / 'Temp/scroll-performance/before-optimization-runtime' / filename).read_text(encoding='utf-8-sig')
    before = before.replace('Scroller.Update(1f / 60f)', 'Scroller.Update(Time.unscaledDeltaTime)')
    after = (ROOT / 'Assets/Runtime' / filename).read_text(encoding='utf-8-sig')
    patch.extend(difflib.unified_diff(before.splitlines(True), after.splitlines(True), f'a/Assets/Runtime/{filename}', f'b/Assets/Runtime/{filename}', n=0))
(HERE / 'optimization.patch').write_text(''.join(patch), encoding='utf-8')
print(json.dumps(summary, indent=2))
