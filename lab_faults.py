from lab_tools import *
with stage('faults') as (tmp,m):
    exe=build(tmp,m,src/'LabFaults.cs',resources=False)
    m['cases']=run(tmp,[exe]).splitlines()
    print(m['cases'])
    check(m['cases'][-1]=='PASS 81','fault coverage')
