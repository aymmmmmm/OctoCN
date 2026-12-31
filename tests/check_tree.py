"""Portable structural and regression checks. No client, output files or GUI."""
import argparse
import ast
import hashlib
import json
import os
from pathlib import Path
import re
import sys
import subprocess
import zipfile

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / 'tools'))
from project import (ASSETS, CS_TESTS, DATA, DOCS, FIXTURES, LUA_TESTS, ROOT, SRC,
                     TESTS, TOOLS, baseline, legacy_plans, sources)
from lab_copy import check, sha


def check_layout(pin):
    base = baseline()
    code = sources()
    files = {p.relative_to(ROOT).as_posix():p for folder in [SRC,ASSETS,DATA]
             for p in folder.rglob('*') if p.is_file() and not p.name.startswith(('._','.DS_Store'))}
    for path in base['5.7.0']:
        check(path in files, 'Missing production input '+path)
    if pin:
        # Keep the release, launcher and translation changes independently pinned.
        delta=json.loads((FIXTURES/'quick-login.json').read_bytes())
        check(all(k.startswith(('src/UI/','src/Accounts/')) or k=='src/Launcher/Launch.cs'
                  for k in delta),'Unexpected change outside the login preview')
        from reviewed import native_source
        review=json.loads((FIXTURES/'localization570.json').read_bytes())
        check(set(review['inputs'])=={'src/Core/Schema.cs','src/Installer/Install.cs','data/Review570.tsv',
              'src/Localization/Display5512.lua','src/Localization/Tooltip556.lua',
              'src/Localization/Quests570.lua','src/Localization/Roles570.lua','src/Localization/Items570.lua'},
              'Unexpected localization scope')
        check(hashlib.sha256(native_source().encode()).hexdigest()==review['native_source'],'Native review changed')
        compat=json.loads((FIXTURES/'compat570.json').read_bytes())
        allowed="""Core/CascBuilders Core/CascEngine Core/NativeTables Installer/Diagnostics
                   Installer/Difference Installer/Guard557 Installer/Install Installer/Ownership
                   Installer/Updates Localization/DualLocale Localization/LocaleOptions UI/Desktop UI/TaskRunner"""
        check(set(compat)=={'src/'+x+'.cs' for x in allowed.split()},'Unexpected installer compatibility scope')
        casc=json.loads((FIXTURES/'casc570.json').read_bytes())
        scope='''Core/CascBuilders Core/CascEngine Core/NativeAssets Core/NativeProjection Core/NativeTables
                 Core/Resources Installer/Diagnostics Installer/Guard557 Installer/Install Installer/Legacy54
                 Installer/Ownership Installer/SwitchJournal Installer/Updates Installer/Workflow
                 Localization/DualLocale Localization/LocaleOptions UI/AccountsView UI/Desktop UI/Pages
                 UI/Session UI/TaskRunner'''
        check(set(casc)=={'src/'+x+'.cs' for x in scope.split()},'Unexpected CASC compatibility scope')
        release=json.loads((FIXTURES/'release571.json').read_bytes())
        version_files="""Installer/Difference Installer/Install Installer/Ownership Launcher/Launch
                         Localization/Language UI/Desktop UI/Draw UI/Window"""
        check(set(release)=={'src/'+x+'.cs' for x in version_files.split()} | {'src/app.manifest'},
              'Unexpected 5.7.1 version scope')
        expected={**base['5.7.0'],**delta,**review['inputs'],**compat,**casc,**release}
        diff=set(files).symmetric_difference(expected)
        diff.update(path for path,p in files.items() if sha(p)!=expected.get(path))
        check(not diff,'Drift from reviewed 5.7.0 inputs: '+str(sorted(diff)))
    check(set(base['5.6.7']['code']) <= set(code), 'Earlier production module missing')
    check(sha(FIXTURES/'LoginStore567.cs')==base['5.6.7']['code']['LoginStore.cs'],'old account file changed')
    check(not list(ROOT.glob('[A-Z]*.cs')),'Legacy C# entry at repository root')
    for ext in ('*.cs','*.py','*.lua'):
        check(not list((ROOT/'experiments').rglob(ext)),'Parallel source tree')
    for path in [ROOT/'octocn.py',*TOOLS.glob('*.py'),*TESTS.glob('*.py')]:
        if path.name.startswith('._'):
            continue
        ast.parse(path.read_text(encoding='utf8'),str(path))
    for folder,names in [(CS_TESTS,['LabAccounts570','LabQuickLogin','LabCommandFixture','LabContract','LabFaults',
            'LabForever567','LabLogin','LabOfficial566','LabReuse','LabStandalone','LabText570',
            'LabUnified','R2Cases','R3Cases','SyntheticPhase','PhaseDriver','PhaseQuota',
            'PhaseHistory','PhaseStorage','PhaseContent','PhaseRecovery']),
            (LUA_TESTS,['test556','test560','test570','locale_model','lab_matrix','Dictionary565','host_cases','Host141'])]:
        for name in names:
            check((folder/(name+('.cs' if folder==CS_TESTS else '.lua'))).is_file(),'Missing test '+name)
    subprocess.run([sys.executable,'-B',str(DOCS/'guide'/'render.py'),'--check'],check=True)
    english = ROOT / 'README.en.md'
    chinese = ROOT / 'README.md'
    for source, target in ((chinese, english), (english, chinese)):
        check(f']({target.name})' in source.read_text(encoding='utf8'), 'Missing language switch in '+source.name)
    for path in [chinese,english,ROOT/'CHANGELOG.md',*DOCS.glob('*.md')]:
        if path.name.startswith('._'):
            continue
        for url in re.findall(r'\]\(([^)]+)\)',path.read_text(encoding='utf8')):
            if url.startswith(('https://','http://','#','mailto:')):
                continue
            check((path.parent/url.split('#')[0]).exists(),f'Invalid link in {path.name}: {url}')
    print(f"Checked {len(code)} production C# files and {len(files)} build inputs; baseline lock: {pin}")


def check_inputs():
    import compile_spells
    base = baseline()['5.6.7']
    plans = legacy_plans()
    lock = json.loads((DATA/'payload.lock.json').read_bytes())
    z = Path(os.environ['OCTOCN_INPUT']) / lock['zip_name']
    check(sha(z)==lock['zip_sha256'],'Private archive changed')
    with zipfile.ZipFile(z) as f:
        exe=f.read(lock['exe_name'])
    check(hashlib.sha256(exe).hexdigest()==lock['exe_sha256'],'Input package changed')
    meta=lock['payload_meta']
    payload=exe[-meta['payload_bytes']:]
    check(hashlib.sha256(payload).hexdigest()==meta['payload_sha256']==base['payload_sha256'],'Payload changed')
    check(sha(DATA/'AliasSizes.gz')==base['alias_sizes'],'Alias data changed')
    _,stats=compile_spells.compile_pack({})
    check(stats['sha256']==json.loads((FIXTURES/'localization570.json').read_bytes())['rule_hash'],'Translation pack changed')
    print('Verified',len(plans),'legacy test plans, payload, alias table and translation pack')


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--baseline',action='store_true')
    parser.add_argument('--resources',action='store_true')
    args=parser.parse_args()
    check_layout(args.baseline)
    if args.resources:
        check_inputs()
