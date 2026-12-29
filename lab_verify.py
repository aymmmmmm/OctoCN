"""Validate built artifacts and the preserved historical snapshot, without starting either GUI."""
from pathlib import Path
import argparse,json,zipfile,hashlib,os,subprocess
from lab_copy import check,sha
here=Path(__file__).resolve().parent
release=here/'dist'/'5.6.0-Experimental'
def digest(raw):return hashlib.sha256(raw).hexdigest()
def compare_r3(snapshot):
    r3=Path(os.environ['OCTOCN_R3']).resolve()
    baseline=json.loads(snapshot.read_bytes())
    for path,expected in baseline['input'].items():check(sha(r3/path)==expected,'changed R3 file '+path)
    for key,cmd in [('head',['rev-parse','HEAD']),('status',['status','--porcelain=v1','-uall'])]:
        value=subprocess.check_output(['git','--no-optional-locks',*cmd],cwd=r3).decode('utf8').replace('\r\n','\n')
        check(value.rstrip('\n')==baseline[key].rstrip('\n'),'R3 history '+key)
    return {'files':len(baseline['input']),'head':baseline['head'],'status_unchanged':True,
            'r3_binaries':{Path(p).name:h for p,h in baseline['input'].items() if p.endswith(('.exe','.zip'))}}
def verify():
    passed=[(p,json.loads(p.read_bytes())) for p in release.glob('code-review-*.json')]
    passed=[(p,row) for p,row in passed if row.get('all_passed') and row.get('offline_zip')]
    check(len(passed)==1,'expected one full release')
    record,m=passed[0]
    check(m['removed'] and not Path(m['temp']).exists() and m['passed_baseline'],'synthetic review')
    check(all(sha(here/n)==h for n,h in m['sources'].items()),'source changed after build')
    check('gated=False' in m['assemblies']['compat'] and 'gated=True' in m['assemblies']['offline'],'gates')
    data={'receipt':record.name,'sources_checked':len(m['sources']),'code_hash':m['code_hash'],'rules':m['rules']['sha256'],'archives':{}}
    payload=json.loads((here/'payload.lock.json').read_bytes())['payload_meta']
    for op in ('','offline_'):
        pack=release/m[op+'zip']
        check(sha(pack)==m[op+'zip_sha256'],'package hash')
        with zipfile.ZipFile(pack) as z:
            names=z.namelist()
            check(z.testzip() is None and len(names)==len(set(names)) and all(Path(n).name==n for n in names),'zip structure')
            binaries=[n for n in names if n.endswith('.exe')]
            check(len(binaries)==1,'one executable')
            name=binaries[0];exe=z.read(name)
            check(digest(exe)==m[op+'exe_sha256'],'executable digest')
            check(digest(exe[-payload['payload_bytes']:])==payload['payload_sha256'],'payload changed')
            hashes={n:h for h,n in [line.split('  ',1) for line in z.read('SHA256.txt').decode('ascii').splitlines()]}
            check(name in hashes and all(digest(z.read(n))==h for n,h in hashes.items()),'internal hashes')
            if op:
                check(set(names)=={name,'SHA256.txt','离线实验说明.txt','lab_copy.py','lab_runner.py','lab-base-70938.json'},'lab contents')
                check(z.read('离线实验说明.txt').decode('utf-8-sig')==(here/'LAB-5.6.0.md').read_text('utf8'),'lab text')
                for n in ('lab_copy.py','lab_runner.py','lab-base-70938.json'):check(z.read(n)==(here/n).read_bytes(),'lab source bytes')
            else:
                check(set(names)=={name,'SHA256.txt','使用说明.txt'} and (release/name).read_bytes()==exe,'compat contents')
                check(z.read('使用说明.txt').decode('utf-8-sig')==(here/'TESTING-5.6.0.md').read_text('utf8'),'compat text')
            data['archives'][pack.name]={'sha256':sha(pack),'bytes':pack.stat().st_size,'exe':name,'exe_sha256':digest(exe),'exe_bytes':len(exe),'names':names}
    data['payload']={'bytes':payload['payload_bytes'],'sha256':payload['payload_sha256']}
    return data

if __name__=='__main__':
    p=argparse.ArgumentParser()
    p.add_argument('--baseline',type=Path)
    p.add_argument('--baseline-only',action='store_true')
    opts=p.parse_args()
    result={} if opts.baseline_only else verify()
    if opts.baseline:result['preserved']=compare_r3(opts.baseline)
    print(json.dumps(result,indent=2,ensure_ascii=False))
