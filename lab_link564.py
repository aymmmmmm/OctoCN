"""Use only an isolated console probe to serialize and read a Windows shortcut; no shell invocation."""
from lab_tools import *
release=next(x for p in out.glob('run-release-*.json') if (x:=json.loads(p.read_bytes()))['passed'])
with stage('windows-link') as (tmp,m):
    driver=src/'LabLink564.cs'
    build(tmp,m,src/'LabContract.cs')
    m['driver']=sha(driver)
    check(m['code']==release['code'] and m['rule_hash']==release['rule_hash'],'source or rules changed')
    with zipfile.ZipFile(out/release['zip']) as z:
        blob=z.read(next(k for k in z.namelist() if k.endswith('.exe')))
    candidate=tmp/'candidate.pkg'
    candidate.write_bytes(blob)
    check(sha(candidate)==release['exe_sha256'],'release bytes')
    path=tmp/'Map.cs'
    path.write_text(path.read_text().split(' internal class Test')[0])
    csc=Path(os.environ['WINDIR'])/'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    run(tmp,[csc,*release['flags'],'/main:Installer','/out:probe.exe',path,driver,*[src/k for k in m['code']]])
    m['probe']=run(tmp,[tmp/'probe.exe','-config',r'OctoCN_Community564\zhCN.wtf']).strip().splitlines()
    check(len(m['probe'])==3 and m['probe'][0].startswith('PASS Windows shortcut'),'probe')
    m['links']=[str(p) for p in tmp.rglob('*.lnk')]
    check(len(m['links'])==1,'single isolated shortcut')
    m['gui_executions']=0
    print(m['probe'])
