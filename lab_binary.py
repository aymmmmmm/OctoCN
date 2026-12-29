"""Read the two signed-off PE copies, never call a GUI or installation entry point."""
from lab_tools import *
import csv
import lab_verify

def audit(paired):
    current=lab_verify.verify()
    r3=Path(os.environ['OCTOCN_R3'])/'dist/5.5.13-R3'
    old=json.loads((r3/'code-review-684b5d16ba4a.json').read_bytes())
    new=next(i for n,i in current['archives'].items() if 'Compat' in n)
    with paired.open(encoding='utf-8-sig') as f:record=list(csv.DictReader(f))
    with stage('binary') as (tmp,d):
        reader=src/'LabBinary.cs'
        d['driver']=sha(reader)
        csc=Path(os.environ['WINDIR'])/'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
        run(tmp,[csc,'/nologo','/codepage:65001','/optimize+','/platform:x64','/out:check.exe',reader])
        d['report']=paired.name
        for version,source,digest in [('r3',r3/'OctoCN-5.5.13-R3-Guard-x64.exe',old['exe_sha256']),
                ('compat',lab_verify.release/new['exe'],new['exe_sha256'])]:
            target=tmp/source.name
            shutil.copyfile(source,target)
            check(sha(target)==digest,'copy')
            expected={int(row['id']):[row[version+'_'+k] for k in ('raw_sha256','content','encoding')] for row in record if row[version+'_content']}
            a=run(tmp,[tmp/'check.exe',fixture(),target]).strip().splitlines()
            got={int(k):[h,c,e] for k,h,c,e in (line.split() for line in a)}
            check(len(got)==len(a) and len(got)>290 and got==expected,version+' mismatch')
            d[version]={'binary_sha256':digest,'all_digests':len(got)}
            print(version,'actual executable',len(got),'verified',flush=True)
if __name__=='__main__':audit((out/sys.argv[1]).resolve())
