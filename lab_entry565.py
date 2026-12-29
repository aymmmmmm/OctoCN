"""Exercise packaged bytes without starting any production executable, creating real links, or accessing Desktop."""
from lab_tools import *
release=next(x for p in out.glob('run-release-*.json') if (x:=json.loads(p.read_bytes()))['passed'])
with stage('entry565') as (tmp,m):
    exe=build(tmp,m,src/'LabStandalone.cs')
    check(m['code']==release['code'] and m['rule_hash']==release['rule_hash'],'source or rules changed')
    with zipfile.ZipFile(out/release['zip']) as z:
        blob=z.read(next(k for k in z.namelist() if k.endswith('.exe')))
    candidate=tmp/'candidate.pkg'
    candidate.write_bytes(blob)
    check(sha(candidate)==release['exe_sha256'],'release bytes')
    m['stub_sha256']=hashlib.sha256(blob[:release['stub']]).hexdigest()
    m['size']=release['stub']
    m['test']=run(tmp,[exe]).strip().splitlines()
    print(m['test'][-1])
    check(m['test'][-1]=='TOTAL 15','entry cases')
with stage('reuse563') as (tmp,m):
    driver=tmp/'Reuse.cs'
    driver.write_text((src/'LabReuse.cs').read_text('utf8').replace('5.6.2','5.6.3'),'utf8')
    exe=build(tmp,m,driver)
    prior=Path(os.environ['OLD563'])
    coverage=json.loads((prior/'dual-coverage.json').read_bytes())['art']
    for dst,suffix in [('pair.txt','-2-zhCN.txt'),('single.txt','-1-enUS.txt')]:
        name,h=next((k,v) for k,v in coverage['plans'].items() if k.endswith(suffix))
        shutil.copyfile(prior/name,tmp/dst)
        check(sha(tmp/dst)==h,'archive')
        m[name]=h
    m['result']=run(tmp,[exe])
    print(m['result'])
with stage('reuse564') as (tmp,m):
    driver=tmp/'Reuse.cs'
    driver.write_text((src/'LabReuse.cs').read_text('utf8').replace('5.6.2','5.6.4'),'utf8')
    exe=build(tmp,m,driver)
    prior=Path(os.environ['OLD564'])
    coverage=json.loads((prior/'dual-coverage.json').read_bytes())['art']
    for dst,suffix in [('pair.txt','-2-zhCN.txt'),('single.txt','-1-enUS.txt')]:
        name,h=next((k,v) for k,v in coverage['plans'].items() if k.endswith(suffix))
        shutil.copyfile(prior/name,tmp/dst)
        check(sha(tmp/dst)==h,'archive')
        m[name]=h
    m['result']=run(tmp,[exe])
    print(m['result'])
