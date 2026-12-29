from lab_tools import *
prior=Path(os.environ['OLD562'])
coverage=json.loads((prior/'dual-coverage.json').read_bytes())['art']
with stage('reuse562') as (tmp,m):
    exe=build(tmp,m,src/'LabReuse.cs')
    for dst,suffix in [('pair.txt','-2-zhCN.txt'),('single.txt','-1-enUS.txt')]:
        name,h=next((k,v) for k,v in coverage['plans'].items() if k.endswith(suffix))
        shutil.copyfile(prior/name,tmp/dst)
        check(sha(tmp/dst)==h,'archive')
        m[name]=h
    m['result']=run(tmp,[exe])
    print(m['result'])