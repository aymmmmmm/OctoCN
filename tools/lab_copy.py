"""Build one isolated test fixture from an OctoCN journal. No game executables or settings."""
import argparse, hashlib, json, os, re, shutil, sys, tempfile, uuid
from pathlib import Path

def sha(path):
    with path.open('rb') as inp:
        digest=hashlib.sha256()
        for chunk in iter(lambda:inp.read(1<<20),b''):
            digest.update(chunk)
        return digest.hexdigest()

def check(flag,desc):
    if not flag: raise ValueError(desc)

def plain(p):
    return not p.is_symlink() and not (hasattr(p,'is_junction') and p.is_junction()) and (not p.is_file() or p.stat().st_nlink==1) and p.name!='.git' and p.resolve()==p

def validated(d):
    check(re.fullmatch('[a-f0-9]{16}',d['token']), 'bad token')
    tmp=Path(d['work'])
    check(tmp.parent==Path(tempfile.gettempdir()).resolve() and tmp.name=='Octo56-'+d['token'] and plain(tmp) and plain(tmp/'.owner') and (tmp/'.owner').read_text()==d['token'],'not this test copy')
    return tmp

def clean(d,record):
    tmp=validated(d)
    for p in tmp.rglob('*'):
        check(plain(p),'unexpected path '+str(p))
        check(p.name.casefold() not in ('.git','wtf','screenshots','savedvariables','interface','.svn'),'personal data or project')
    record()
    shutil.rmtree(tmp)
    d['cleaned']=not tmp.exists()
    record()
    check(d['cleaned'],'cleanup')

def make(client,d,record):
    src=client.resolve()
    known=json.loads((Path(__file__).resolve().parents[1]/'tests'/'fixtures'/'lab-base-70938.json').read_bytes())
    check(len(known)==121 and all(re.fullmatch('[a-f0-9]{64}',v) for v in known.values()),'expected locked sample')
    meta=[rel for rel in known if rel=='.build.info' or rel.endswith('.idx')]
    check(len(meta)==17 and all(rel=='.build.info' or re.fullmatch(r'Data/data/[a-f0-9]{10}\.idx',rel) for rel in meta),'metadata manifest')
    def matched(parent):
        return all((parent/rel).is_file() and (parent/rel).resolve()==parent/rel and sha(parent/rel)==known[rel] for rel in meta)
    old=src
    journal=None
    if not matched(src):
        for name in ('OctoCN-Community5512','OctoCN-Community556'):
            store=src/name
            marker=store/'active.txt'
            if not marker.is_file():continue
            check(marker.resolve()==marker,'unsafe journal')
            uid,state=marker.read_text(encoding='utf-8-sig').splitlines()[:2]
            check(re.fullmatch('[a-f0-9]{32}',uid) and state=='installed','expected installed journal')
            candidate=store/'backups'/uid
            if not matched(candidate):continue
            plan=candidate/'plan.txt'
            check(plan.resolve()==plan and plan.is_file(),'journal')
            entries={}
            for line in plan.read_text(encoding='utf-8-sig').splitlines():
                if not line.startswith(('ORIG|','VOLUME|')):continue
                tag,rel,h=line.split('|')
                check(rel not in entries and known.get(rel)==h and (tag=='ORIG')==(rel in meta),'plan differs from locked sample')
                entries[rel]=h
            check(len(entries)==120,'incomplete reference')
            old=candidate;journal=sha(plan);break
        check(old!=src,'缺少完整的 70938 prod20 原版元数据或对应安装备份。已停止。')
    key='c19e6c3eead9e199eb89eaf7cb60e928'
    cfg='Data/config/'+key[:2]+'/'+key[2:4]+'/'+key
    paths={}
    for rel,h in known.items():
        check(rel in meta or rel==cfg or re.fullmatch(r'Data/data/data\.\d{3}',rel),'unknown file')
        path=(old if rel in meta else src)/rel
        check(path.resolve()==path and path.is_file(),'missing plain source')
        paths[rel]=(path,h)
    check(cfg in paths and {f'Data/data/data.{i:03}' for i in range(103)}<=paths.keys(),'incomplete data')
    root=validated(d)/'original'
    check(not root.exists(),'already present')
    total=sum(path.stat().st_size for path,_ in paths.values())
    reserve=14*1024**3
    check(shutil.disk_usage(root.parent).free>=total+reserve,'insufficient temporary disk space')
    d.update(key=key,total=total,source_journal_sha256=journal,originals={})
    record()
    for rel,(path,h) in sorted(paths.items(),key=lambda kv:('/data.' in kv[0],kv[0])):
        target=root/rel
        target.parent.mkdir(parents=True,exist_ok=True)
        check(shutil.disk_usage(root).free>=path.stat().st_size+reserve,'reserve')
        with path.open('rb') as i, target.open('xb') as o:shutil.copyfileobj(i,o,4*1024**2)
        check(sha(target)==h,'copy hash '+rel)
        d['originals'][rel]=h
        if len(d['originals'])%8==0: record();print(len(d['originals']),len(paths),flush=True)
    (root/'_forever_').mkdir()
    (root/'_forever_'/'Wow.exe').write_bytes(b'fixture')
    (root/'.octo-forever').write_bytes(b'fixture')
    reference=root.parent/'reference'
    for rel,h in d['originals'].items():
        if rel!='.build.info' and not rel.endswith('.idx'):continue
        dest=reference/rel;dest.parent.mkdir(exist_ok=True,parents=True)
        shutil.copyfile(root/rel,dest)
        check(sha(dest)==h,'reference metadata')
    d['ready']=True;record()

def verify(d):
    root=validated(d)/'original'
    check(d.get('ready') and (root/'_forever_'/'Wow.exe').read_bytes()==b'fixture','not a test fixture')
    for rel,h in d['originals'].items():
        check((root/rel).resolve().is_relative_to(root) and plain(root/rel) and sha(root/rel)==h,'original changed '+rel)
    check(not [f for f in (root/'Data'/'data').iterdir() if f.relative_to(root).as_posix() not in d['originals']],'extra volume/index')
    return root

def main():
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument('action',choices=['copy','verify','clean'])
    p.add_argument('record',type=Path)
    p.add_argument('--client',type=Path)
    a=p.parse_args()
    note=a.record.resolve()
    def record():
        note.write_text(json.dumps(d,ensure_ascii=False,indent=2),encoding='utf-8')
    if a.action=='copy':
        check(not note.exists() and a.client and not note.is_relative_to(a.client.resolve()),'fresh external receipt + client required')
        token=uuid.uuid4().hex[:16]
        tmp=Path(tempfile.gettempdir()).resolve()/('Octo56-'+token)
        tmp.mkdir();(tmp/'.owner').write_text(token)
        d=dict(work=str(tmp),token=token,ready=False,cleaned=False)
        try:
            record()
            make(a.client,d,record)
        finally:
            if not d['ready']: clean(d,record)
    else:
        d=json.loads(note.read_bytes())
        if a.action=='verify':
            verify(d);d['verified_after']=True;record()
        else:
            clean(d,record)
    print(d['work'],d['ready'],d['cleaned'])

if __name__=='__main__':main()
