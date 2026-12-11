#!/usr/bin/env python3
"""Build the separate, ODbL-licensed Bihar lookup data from the pinned GeoJSON."""
import json
import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
SEED = ROOT / 'src/Khabarwa.Infrastructure/Data/Migrations/20261210000200_RegionAndCategoryMasters.cs'
OUTPUT = ROOT / 'src/Khabarwa.UI/wwwroot/geo/bihar-districts.json'
ALIASES = {'Kaimur': 'Kaimur (Bhabua)', 'West Champaran': 'Pashchim Champaran',
           'East Champaran': 'Purba Champaran'}

def points(value):
    if value and isinstance(value[0], (int, float)):
        yield value
    else:
        for child in value:
            yield from points(child)

def convert_ring(ring):
    # Integer coordinates at 1e-4 degrees (~11 m), delta-encoded per ring.
    result, x0, y0 = [], 0, 0
    for x, y, *_ in ring:
        x, y = round(x * 10_000), round(y * 10_000)
        if result and (x, y) == (x0, y0):
            continue
        result.extend((x - x0, y - y0))
        x0, y0 = x, y
    if len(result) < 8 or (x0, y0) != tuple(result[:2]):
        raise ValueError('Invalid or collapsed ring')
    return result

with open(sys.argv[1], encoding='utf-8') as file:
    features = json.load(file)['features']
districts = re.findall(r'InsertData\("Districts".*?new Guid\("[^"]+"\), "([^"]+)", "[^"]+", "([^"]+)"', SEED.read_text())
assert len(districts) == len({slug for _, slug in districts}) == 38
data = {}
for name, slug in districts:
    candidates = []
    for f in features:
        if f['properties']['shapeName'] != ALIASES.get(name, name):
            continue
        g = f['geometry']
        coordinates = list(points(g['coordinates']))
        if all(82.9 < x < 89 and 24 < y < 28 for x, y, *_ in coordinates):
            candidates.append(g)
    if len(candidates) != 1:
        raise ValueError(f'{name}: expected one Bihar geometry, got {len(candidates)}')
    g, = candidates
    assert g['type'] in ('Polygon', 'MultiPolygon')
    polygons = [g['coordinates']] if g['type'] == 'Polygon' else g['coordinates']
    data[slug] = [[convert_ring(ring) for ring in polygon] for polygon in polygons]
OUTPUT.write_text(json.dumps(data, separators=(',', ':'), sort_keys=True) + '\n', encoding='utf-8')
