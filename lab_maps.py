from lab_tools import *
from lab_evidence import rows,read
import csv
with stage('maps') as (tmp,m):
    program=build(tmp,m,src/'LabMaps.cs',resources=False)
    m['out']=run(tmp,[program,fixture()])
    old=rows(Path(os.environ['OCTO_P2'])/'txn-enUS-e3dd13b354e1-1-enUS.txt')
    maps=rows(tmp/'maps.txt')
    d=list(csv.DictReader(read(out.parent/'OctoCN-5.6-locale-review-01a2b503'/'texture-review.csv').splitlines()))
    blank=set(read(tmp/'missing-sizes.txt').splitlines())
    m['zero_ids']=sum(x['fid'] in blank for x in d)
    m['equal']=sum(old[k]==v for k,v in maps.items())
    print(m['out'],m['equal'],m['zero_ids'])
    check(m['zero_ids']==3243 and m['equal']==13181,'missing donor types')
