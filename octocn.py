"""Single entry point for the OctoCN source tree. Never starts the installer or client."""
import argparse
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile

ROOT = Path(__file__).resolve().parent
TOOLS = ROOT / 'tools'


def execute(script, *args, env=None):
    subprocess.run([sys.executable, '-B', '-X', 'utf8', str(script), *args],
                   cwd=ROOT, env=env, check=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    commands = parser.add_subparsers(dest='command', required=True)
    check = commands.add_parser('check', help='check the tree without starting Windows tools')
    check.add_argument('--baseline', action='store_true', help='verify original inputs plus the pinned quick sign-in preview delta')
    check.add_argument('--resources', action='store_true', help='also verify local language and history inputs')
    for action in ('build', 'verify', 'recovery'):
        sub = commands.add_parser(action, help={'build':'compile and run release contracts',
            'verify':'build and run the complete offline suite', 'recovery':'only test synthetic upgrades and rollback'}[action])
        sub.add_argument('--out', type=Path, help='new, short Windows output directory')
        if action == 'build':
            sub.add_argument('--package', action='store_true', help='write an EXE and ZIP locally')
    args = parser.parse_args()
    if args.command == 'check':
        flags = [name for name in ('--baseline','--resources') if getattr(args,name[2:])]
        execute(ROOT/'tests'/'check_tree.py', *flags)
        return
    if os.name != 'nt' or sys.version_info < (3,12):
        parser.error('Build and Windows regressions require Windows x64 and Python 3.12+. Use check for portable checks.')
    csc = Path(os.environ['WINDIR'])/'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    if not csc.is_file():
        parser.error('Missing x64 .NET Framework compiler')
    if args.command == 'verify' and not shutil.which('lua'):
        parser.error('Missing Lua on PATH')
    for key in ('OCTOCN_INPUT','OCTOCN_DATA'):
        if not os.environ.get(key) or not Path(os.environ[key]).is_absolute():
            parser.error('Set '+key+' to a local data directory before building')
    if args.command == 'verify':
        execute(ROOT/'tests'/'check_tree.py','--resources')
    elif args.command == 'build' and args.package:
        execute(ROOT/'tests'/'check_tree.py')
    if args.out:
        out = args.out.resolve()
        out.mkdir(exist_ok=False,parents=True)
    else:
        parent = ROOT/'artifacts'
        parent.mkdir(exist_ok=True)
        out = Path(tempfile.mkdtemp(prefix='run-',dir=parent))
    env = os.environ.copy()
    env.update({key:str(out) for key in ('OCTOCN_AUDIT','TEMP','TMP','TMPDIR')})
    print('Output',out,flush=True)
    if args.command == 'verify':
        for program in ('verify_text.py','verify_accounts.py','verify_recovery.py'):
            execute(TOOLS/program,env=env)
    if args.command == 'recovery':
        execute(TOOLS/'verify_recovery.py',env=env)
        return
    package = args.command == 'verify' or args.package
    execute(TOOLS/'build_offline.py', *(['--package'] if package else []), env=env)
    if args.command == 'verify':
        execute(TOOLS/'verify_login.py',env=env)


if __name__ == '__main__':
    try:
        main()
    except subprocess.CalledProcessError as err:
        sys.exit(err.returncode)
