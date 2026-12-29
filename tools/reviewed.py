"""Compile reviewed field changes for both installer and display rules."""
import csv
import json
from pathlib import Path

DATA = Path(__file__).resolve().parents[1] / 'data' / 'Review570.tsv'
TABLES = {'Spell': (1140089, (1, 2)), 'ItemSearchName': (1273408, (0,)),
          'ItemSparse': (1572924, (0, 4)), 'ItemSet': (1343609, (0,)),
          'SpellItemEnchantment': (1362771, (0,))}


def changes():
    seen = set()
    with DATA.open(encoding='utf-8', newline='') as f:
        src = csv.reader(f, delimiter='\t', quoting=csv.QUOTE_NONE)
        if next(src) != 'table id column scope english previous chinese'.split():
            raise ValueError('Review570 header')
        for name, rid, col, scope, text, prev, zh in src:
            fid, cols = TABLES[name]
            rid, col = int(rid), int(col)
            key = fid, rid, col
            if (not 0 < rid <= 0xffffffff or col not in cols or key in seen or
                    scope not in ('both', 'native', 'display') or prev == zh or
                    not all(s and s.isprintable() for s in (text, prev, zh))):
                raise ValueError(f'Invalid or duplicate correction: {key}')
            seen.add(key)
            yield name, key, scope, (text, prev, zh)


def native_source():
    # Build a literal lookup alongside Map.cs. No parsing of external files at install time.
    lines = ['internal static partial class Wdc5Merger {',
             '    static readonly System.Collections.Generic.Dictionary<ulong, string[]> Reviewed570 =',
             '        new System.Collections.Generic.Dictionary<ulong, string[]> {']
    for name, (fid, rid, col), scope, values in changes():
        if scope != 'display':
            literals = ', '.join(json.dumps(s, ensure_ascii=False) for s in values)
            lines.append('            { ReviewKey(%d, %d, %d), new string[] { %s } },' %
                         (fid, rid, col, literals))
    return '\n'.join(lines + ['        };', '}', ''])


def display_changes():
    spells, items = {}, {}
    for name, (_, rid, col), scope, values in changes():
        if scope == 'native':
            continue
        if name == 'Spell':
            spells[rid, '法术' if col == 1 else '光环'] = values
        elif name == 'ItemSearchName' or (name == 'ItemSparse' and col == 4):
            if items.setdefault(rid, values) != values:
                raise ValueError(f'Conflicting display name: {rid}')
        else:
            raise ValueError(f'Unsupported display field: {name} {rid}')
    return spells, items
