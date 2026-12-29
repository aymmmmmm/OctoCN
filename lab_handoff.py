"""Verify retry identity independently of persistent cache on the 103 owned fixture volumes."""
from lab_tools import *
import re
if __name__=='__main__':
    root=fixture()
    inventory=json.loads((out/'isolation.json').read_bytes())['originals']
    rel=[k+'|'+v for k,v in inventory.items() if re.fullmatch(r'Data/data/data\.\d+',k)]
    check(len(rel)==103,'volume count')
    with stage('handoff') as (tmp,m):
        (tmp/'original.txt').write_text('\n'.join(rel),'ascii')
        exe=build(tmp,m,src/'LabHandoff.cs',resources=False)
        m['result']=run(tmp,[exe,root])
        print(m['result'])
