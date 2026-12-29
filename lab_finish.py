"""Recheck original volumes. Archive all exact rollback inputs before removing owned fixture files."""
from lab_tools import *
import re,datetime,lab_copy
meta=out/'isolation.json'
def get(p):return json.loads(p.read_bytes())
def inventory():
    sys.path.append(os.environ['OCTO_P3'])
    import isolated
    record=get(Path(os.environ['P4'])/'before.json')
    old=get(Path(os.environ['OCTO_P2'])/'r3-baseline.json')['input']
    r3=Path(os.environ['OCTOCN_R3'])
    protected=isolated.snapshot()
    prev=Path(os.environ['OCTO_PREV'])/'dist/5.6.0-Experimental'
    status=dict(time=isolated.now(),live_files=len(protected),changed=[k for k,v in protected.items() if record['checks'].get(k)!=v],
          settings=record['account_stats']=={n:[len(l),hashlib.sha256(json.dumps(l).encode()).hexdigest()] for n,l in isolated.account_stats().items()},r3=len(old),
          r3_changes=[n for n,h in old.items() if not (r3/n).is_file() or sha(r3/n)!=h],
          prev_changed=[n for n,h in record['packages'].items() if not (prev/n).is_file() or sha(prev/n)!=h["sha256"]])
    print(status)
    write(out/'preservation.json',status)
def tidy():
    sys.path.append(os.environ['OCTO_P3'])
    from cleanup import quiet
    d=get(meta)
    root=fixture()
    tmp=validated(d)
    def record():write(meta,d)
    quiet(tmp)
    b=root/'OctoCN-Community5512'/'backups'
    check(b.is_dir() and all(plain(p) and p.name.lower() not in {'.git','wtf','screenshots','account','interface','savedvariables','.svn'} for p in tmp.rglob('*')),'personal data or links')
    check(all(not (b.parent/n).exists() for n in ('active.txt','pending.txt','switch-r2.txt')),'incomplete rollback')
    for entry in b.iterdir():
        check(re.fullmatch('[0-9a-f]{32}',entry.name) and entry.is_dir(),'transaction directory')
        for item in entry.iterdir():
            if item.is_file() and item.name=='zhCN.wtf':
                check(item.read_bytes()==b'SET textLocale "zhCN"\r\nSET audioLocale "enUS"\r\n','private settings')
        plan=entry/'plan.txt'
        if plan.exists():
            for line in plan.read_text('utf-8-sig').splitlines():
                if line.startswith('ORIG|'):
                    _,rel,digest=line.split('|')
                    check(rel in d['originals'] and d['originals'][rel]==digest and sha(entry/rel)==digest,'backup '+rel)
    files={f.relative_to(b).as_posix():sha(f) for f in b.rglob('*') if f.is_file()}
    check(len(files)>17,'test rollback set')
    archive=out/('rollback-'+d['token']+'.zip')
    if not archive.exists():
        with zipfile.ZipFile(archive,'x',compression=zipfile.ZIP_DEFLATED,compresslevel=1) as z:
            for n in files:z.write(b/n,n)
    with zipfile.ZipFile(archive) as z:
        check(len(z.namelist())==len(files) and set(z.namelist())==set(files),'backup names')
        for n,digest in files.items():
            check(hashlib.sha256(z.read(n)).hexdigest()==digest and sha(b/n)==digest,'archived bytes')
    ledger=dict(zip=archive.name,sha256=sha(archive),count=len(files),files=files,source=str(b))
    write(out/'rollback-ledger.json',ledger)
    print('verified rollback archive',len(files),flush=True)
    check(get(out/'dual-coverage.json').keys()>={'art','core'},'missing test results')
    check(all(get(p)['cleaned'] and not Path(get(p)['temp']).exists() for p in out.glob('run-*.json')),'running stages')
    quiet(tmp)
    lab_copy.verify(d)
    d['verified_after']=True
    d['original_count']=len(d['originals'])
    record()
    print('verified '+str(len(d['originals']))+' files',flush=True)
    quiet(tmp)
    lab_copy.clean(d,record)
    print('cleaned',d['cleaned'],not tmp.exists(),flush=True)
if __name__=='__main__':
    if sys.argv[1:]==['--tidy']:tidy()
    inventory()
