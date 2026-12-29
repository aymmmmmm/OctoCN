"""Rehearse the existing 5.5.6 transaction. Read only the files named by a matching plan."""
from lab_tools import *
import re
STORE='OctoCN-Community556'
def copy(client):
    with stage('old-copy') as (tmp,m):
        base=fixture().parent
        d=json.loads((out/'isolation.json').read_bytes())
        store=client/STORE
        active=store/'active.txt'
        check(plain(active),'old marker')
        uid,phase=active.read_text('utf-8-sig').splitlines()
        check(phase=='installed' and re.fullmatch('[a-f0-9]{32}',uid),'legacy state')
        plan=store/'backups'/uid/'plan.txt'
        check(plain(plan) and sha(plan)==d['source_journal_sha256'],'same source')
        items={}
        old=plan.parent.relative_to(client).as_posix()+'/'
        items[STORE+'/active.txt']=sha(active)
        items[old+'plan.txt']=sha(plan)
        newer={}
        for line in plan.read_text('utf-8-sig').splitlines():
            if not line.startswith(('ORIG|','NEW|','CACHE|')):continue
            f=line.split('|');h=f[-1]
            check(re.fullmatch('[a-f0-9]{64}',h),'legacy digest')
            if f[0]=='CACHE':
                check(len(f)==2,'cache')
                items[old+'Data/data/shmem']=h
                continue
            rel=f[1]
            check(len(f)==3 and (rel=='.build.info' or re.fullmatch('Data/data/[a-f0-9]{10}\\.idx',rel) or rel in
                ('Data/data/data.103','Data/config/cd/ed/cded8c36371e30094bf1dec6891ee5bb')),'unrecognized 5.5.6 file')
            if f[0]=='ORIG':
                check(d['originals'].get(rel)==h,'old source mismatch')
                items[old+rel]=h
            else:
                newer[rel]=h;items[rel]=h
        check(len(items)==39 and len(newer)==19,'5.5.6 transaction set')
        sample=base/'old556'
        sample.mkdir()
        for rel,h in items.items():
            source=client/rel;dest=sample/rel
            check(plain(source) and source.is_file() and sha(source)==h,'source mismatch '+rel)
            dest.parent.mkdir(parents=True,exist_ok=True)
            with source.open('rb') as inp,dest.open('xb') as outp:shutil.copyfileobj(inp,outp,4*1024**2)
            check(sha(dest)==h and sha(source)==h,'copy mismatch')
        m.update(files=items,new=newer,
            scope='19 deployed files, 17 original metadata, old shmem backup, plan and active marker. No live cache or account data.')
        write(out/('old-copy-'+tmp.name[-12:]+'.json'),{'files':items,'new':newer})
        print('5.5.6 verified copies',len(items),'live records',len(newer))
def apply():
    root=fixture()
    base=root.parent
    samples=list(out.glob('old-copy-*.json'))
    check(len(samples)==1,'old sample')
    original=json.loads((out/'isolation.json').read_bytes())['originals']
    r=json.loads(samples[0].read_bytes())
    sample=base/'old556'
    check(plain(sample) and not (root/STORE).exists() and not (root/'Data/data/shmem').exists(),'fresh fixture')
    for marker in ('active.txt','pending.txt','switch-r2.txt'):
        check(not (root/'OctoCN-Community5512'/marker).exists(),'active trial')
    check(len(r['new'])==19 and len(r['files'])==39,'manifest count')
    for rel,h in r['files'].items():
        source=sample/rel;target=root/rel
        check(source.resolve().is_relative_to(sample) and plain(source) and sha(source)==h,'bad input')
        check(target.resolve().is_relative_to(root) and plain(target),'bad output')
        if target.exists():check(rel in r['new'] and original.get(rel)==sha(target),'clean files')
    with stage('legacy') as (tmp,m):
        exe=build(tmp,m,src/'LabLegacy.cs',lab=False)
        for rel,h in sorted(r['files'].items(),key=lambda p:p[0].endswith('/active.txt')):
            target=root/rel
            target.parent.mkdir(exist_ok=True,parents=True)
            shutil.copyfile(sample/rel,target)
            check(sha(target)==h,'test setup')
        m['input']=samples[0].name
        m['result']=run(tmp,[exe,root])
        print(m['result'])
        for rel in r['new']:
            if rel in original:check(sha(root/rel)==original[rel],'restoration '+rel)
            else:check(not (root/rel).exists(),'legacy residue '+rel)
        check(not (root/STORE/'active.txt').exists() and not (root/'Data/data/shmem').exists(),'end state')
        m['exact']=True
if __name__=='__main__':
    if len(sys.argv)==3 and sys.argv[1]=='copy':copy(Path(sys.argv[2]).resolve())
    elif sys.argv[1:]==['apply']:apply()
    else:raise ValueError('use copy <source> or apply')
