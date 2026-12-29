"""One source tree. IDs are calculated in the original flat filename order."""
import hashlib
import json
import os
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
SRC = ROOT / 'src'
ASSETS = ROOT / 'assets'
DATA = ROOT / 'data'
DOCS = ROOT / 'docs'
TESTS = ROOT / 'tests'
CS_TESTS = TESTS / 'csharp'
LUA_TESTS = TESTS / 'lua'
FIXTURES = TESTS / 'fixtures'
TOOLS = ROOT / 'tools'


def sources(root=SRC):
    files = {}
    for path in sorted(root.rglob('*.cs')):
        if path.name.startswith('._'):
            continue
        if (path.name.startswith('Lab') or path.name.endswith('Cases.cs') or
                not path.is_file() or path.is_symlink() or path.resolve() != path):
            raise ValueError(f'Unexpected source: {path}')
        key = path.name.casefold()
        if key in files:
            raise ValueError(f'Duplicate source basename: {path} and {files[key]}')
        files[key] = path
    if not files:
        raise ValueError('No C# sources')
    return {p.name: p for p in sorted(files.values(), key=lambda p: p.name)}


def baseline():
    return json.loads((FIXTURES / 'baseline.json').read_bytes())


def legacy_plans():
    """Read just the two reviewed test manifests, never extract a migration ZIP."""
    import zipfile
    wanted = baseline()['5.6.5']
    folder = os.environ.get('OCTOCN_ARCHIVE_565')
    archive = os.environ.get('OCTOCN_HISTORY')
    if folder:
        plans = {name: (Path(folder) / name).read_bytes() for name in wanted}
    elif archive:
        with zipfile.ZipFile(archive) as z:
            plans = {}
            for name in wanted:
                matches = [f for f in z.infolist() if f.filename.startswith('OctoCN-5.6.5-')
                           and f.filename.endswith('/' + name) and f.file_size <= 8*1024*1024]
                if len(matches) != 1:
                    raise ValueError('Missing or ambiguous 5.6.5 test manifest')
                plans[name] = z.read(matches[0])
    else:
        raise ValueError('Set OCTOCN_HISTORY (outputs.zip) or OCTOCN_ARCHIVE_565 (folder)')
    for name, raw in plans.items():
        if hashlib.sha256(raw).hexdigest() != wanted[name]:
            raise ValueError('5.6.5 test manifest mismatch: ' + name)
    return plans
