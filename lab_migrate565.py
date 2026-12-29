"""Real resource migration on the single idle, physically isolated 103-volume fixture."""
from lab_tools import *
from lab_evidence import rows
get=lambda x:json.loads(x.read_bytes())
root=fixture()
prior=Path(os.environ['OLD564'])
before=get(out/'isolation.json')
def idle():
    return not any((root/'OctoCN-Community5512'/n).exists() for n in ['active.txt','pending.txt','switch-r2.txt']) and not (root/'启动无限.exe').exists()
def baseline():
    check(idle() and all(sha(root/n)==digest for n,digest in before['originals'].items() if not n.endswith(tuple('.%03d'%i for i in range(103)))),'metadata')
    check(len(list((root/'Data/data').glob('data.*')))==103,'volumes')
check(all(get(p)['passed'] for p in out.glob('run-install-*.json')) and len(list(out.glob('run-install-*.json')))==3,'physical trials must finish first')
baseline()
with stage('migration') as (tmp,m):
    drivers={}
    for tag,source,release in [('564',src.parent/'OctoCN-5.6.4',prior),('565',src,out)]:
        work=tmp/tag
        work.mkdir()
        (work/'.owner').write_text(tag)
        inputs=m[tag]={}
        drivers[tag]=build(work,inputs,src/'LabMigration565.cs',source=source)
        record=next(get(p) for p in release.glob('run-release-*.json') if get(p)['passed'])
        check(inputs['code']==record['code'] and inputs['rule_hash']==record['rule_hash'],'shipped input')
        with zipfile.ZipFile(release/record['zip']) as z:
            body=z.read(next(n for n in z.namelist() if n.endswith('.exe')))
        check(hashlib.sha256(body).hexdigest()==record['exe_sha256'],'installer input')
        (work/'input.pkg').write_bytes(body)
        inputs['stub']=hashlib.sha256(body[:record['stub']]).hexdigest()
    log=out/('migration-'+tmp.name[-12:]+'.log')
    m['log']=log.name
    def execute(tag,action):
        with log.open('ab') as output:
            result=subprocess.run([drivers[tag],root,action],cwd=tmp/tag,stdout=output,stderr=subprocess.STDOUT,timeout=1800,creationflags=subprocess.CREATE_NO_WINDOW)
        print(log.read_text('utf8',errors='replace')[-420:],flush=True)
        result.check_returncode()
    try:
        for tag,folder in [('564',prior),('565',out)]:
            execute(tag,tag)
            check(sha(root/'启动无限.exe')==m[tag]['stub'],'installed entry')
            trial=tmp/tag/'result.txt'
            ref=next(folder.glob('txn-zhCN-*-1-zhCN.txt'))
            check(all(rows(trial,p)==rows(ref,p) for p in ['','EN|']),'both branches must match clean install')
            m[tag]['plan']=sha(trial)
            m[tag]['reference']=sha(ref)
            m[tag]['matchesFresh']=True
    finally:
        execute('565','restore')
        baseline()
        m['restored']=True
        m['log_hash']=sha(log)

