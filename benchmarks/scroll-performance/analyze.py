"""Combine repeated samples; CSV values are medians, times are microseconds."""
import csv
import json
import statistics as stats
from pathlib import Path

HERE = Path(__file__).resolve().parent
METRICS = ('usPerOperation', 'framesPerOperation', 'createdPerOperation', 'bindsPerOperation')
data = {}
allocations = {}
for variant in ('baseline', 'current'):
    allocation_report = json.loads((HERE / f'{variant}-allocations.json').read_text())
    allocations[variant] = {tuple(row[k] for k in ('component', 'count', 'axis', 'scenario')): row['allocationEventsPerOperation'] for row in allocation_report['rows']}
    grouped = {}
    for run in ('a', 'b'):
        report = json.loads((HERE / f'{variant}-{run}.json').read_text())
        for row in report['rows']:
            key = tuple(row[k] for k in ('component', 'count', 'axis', 'scenario'))
            if key not in grouped:
                grouped[key] = {metric: [] for metric in METRICS}
                grouped[key]['cells'] = []
                grouped[key]['indicators'] = []
            for metric in METRICS:
                grouped[key][metric].extend(row[metric])
            grouped[key]['cells'].append(row['retainedCells'])
            grouped[key]['indicators'].append(row['indicatorInstances'])
    data[variant] = grouped

rows = []
for key in sorted(set(data['baseline']) | set(data['current'])):
    result = dict(zip(('component', 'count', 'axis', 'scenario'), key))
    for variant in ('baseline', 'current'):
        values = data[variant].get(key)
        if values is None:
            continue
        for metric in METRICS:
            result[f'{variant}_{metric}'] = stats.median(values[metric])
        times = values['usPerOperation']
        quartiles = stats.quantiles(times, n=4)
        result[f'{variant}_time_q1'] = quartiles[0]
        result[f'{variant}_time_q3'] = quartiles[2]
        result[f'{variant}_retainedCells'] = max(values['cells'])
        result[f'{variant}_indicators'] = max(values['indicators'])
        result[f'{variant}_allocationEventsPerOperation'] = allocations[variant].get(key, '')
    if 'baseline_usPerOperation' in result:
        result['time_delta_us'] = result['current_usPerOperation'] - result['baseline_usPerOperation']
        result['time_delta_percent'] = 100 * result['time_delta_us'] / result['baseline_usPerOperation']
    rows.append(result)
fields = list(dict.fromkeys(field for row in rows for field in row))
with (HERE / 'comparison.csv').open('w', newline='', encoding='utf-8-sig') as output:
    writer = csv.DictWriter(output, fieldnames=fields)
    writer.writeheader()
    writer.writerows(rows)
print(f'{len(rows)} scenarios written to comparison.csv')
for row in rows:
    if row['count'] == 10000 and row['axis'] == 1 and row['scenario'] in ('idle', 'drag_update', 'immediate_move', 'smooth_move_complete', 'refresh_keep', 'async_move_complete', 'async_start_stop'):
        print(row['component'], row['scenario'], *(f'{row.get(key, 0):.4f}' for key in ('baseline_usPerOperation', 'current_usPerOperation', 'time_delta_percent', 'baseline_framesPerOperation', 'current_framesPerOperation')))
