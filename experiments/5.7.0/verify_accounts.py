"""Round trip a synthetic account through both actual implementations."""
from lab_tools import *
base=Path(os.environ.get('OCTOCN_SOURCE_567',src.parent/'OctoCN-5.6.7'))
legacy=base/'LoginStore.cs'
with stage('accounts') as (tmp,d):
    d['store567']=sha(legacy)
    check(d['store567']==sha(base.parent/'OctoCN-5.6.6'/'LoginStore.cs'),'older book format')
    versions={}
    for key,source in [('567',base),('570',src)]:
        details={}
        program=build(tmp,details,src/'LabAccounts570.cs',source=source,entry='CrossVersion',resources=False)
        path=tmp/('fixture'+key+'.exe')
        program.rename(path)
        versions[key]=path
        d[key]=details['code']
    d['result']=[]
    for version,action in [('567','seed'),('570','edit'),('567','read'),('570','read')]:
        x=run(tmp,[versions[version],action]).strip()
        check(x=='PASS '+action,'account round trip')
        print(version,x);d['result'].append(version+' '+x)
