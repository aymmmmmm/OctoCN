"""Produce a separate console entry point. The compatibility installer never sees the lab symbol."""
import hashlib,io,json,subprocess,zipfile
from pathlib import Path
HERE=Path(__file__).resolve().parent
LAB='OctoCN-5.6.0-Experimental-zhCN-Offline-x64.exe'
FILES=['build_lab.py','lab_runner.py','lab_copy.py','lab-base-70938.json','LAB-5.6.0.md','LabInstall.cs','LabDonor.cs','LabRelease.cs','LabAssembly.cs']
def digest(b):return hashlib.sha256(b).hexdigest()
def require(cond,message):
    if not cond:raise RuntimeError(message)
def run(tmp,cmd,expected=0):
    r=subprocess.run(cmd,cwd=tmp,capture_output=True,creationflags=subprocess.CREATE_NO_WINDOW,timeout=300)
    txt=(r.stdout+r.stderr).decode('utf8','replace').strip()
    if r.returncode!=expected:raise RuntimeError(txt[:2200])
    return txt
def compile_trial(csc,tmp,sources,compat,payload,code,rules):
    sample=json.loads((HERE/'lab-base-70938.json').read_bytes())
    require(len(sample)==121 and sample['.build.info']=='e261a8428fbf11e722ac5c651b85ebb62c1e7bbaa3a4022962a8b14ff9d5167c','base lock')
    (tmp/'base.sha256').write_bytes(''.join(k+'|'+v+'\n' for k,v in sorted(sample.items())).encode('ascii'))
    shared=[csc,'/nologo','/codepage:65001','/optimize+','/platform:x64','/r:System.Security.dll','/r:System.IO.Compression.dll']
    flags=['/r:System.Windows.Forms.dll','/r:System.Drawing.dll','/define:TEST,OFFLINE_LAB,SEALED_LAB',
           '/resource:Tooltip556.gz,Tooltip556.gz','/resource:base.sha256,base.sha256',
           '/main:LabRelease','/target:exe','/win32manifest:'+str(HERE/'app.manifest'),'/out:'+LAB]
    run(tmp,shared+flags+['Map.cs','Test.cs']+[HERE/n for n in sources+['LabInstall.cs','LabDonor.cs','LabRelease.cs']])
    candidate=tmp/LAB
    with candidate.open('ab') as f:f.write(payload)
    run(tmp,shared+['/out:assembly-check.exe',HERE/'LabAssembly.cs'])
    checks={}
    for name,exe in [('compat',compat),('offline',candidate)]:
        checks[name]=run(tmp,[tmp/'assembly-check.exe',exe,name,code,rules])
        raw=Path(exe).read_bytes()
        require(raw.endswith(payload),'payload')
        for s in ('otco-dev0',str(Path.home()),'TextureCases.cs'):
            require(not any(s.encode(encoding).lower() in raw.lower() for encoding in ['utf8','utf-16le']),'embedded workspace path')
    checks['help']=run(tmp,[candidate,'--help'])
    checks['direct_path_refused']=run(tmp,[candidate,tmp/'not-a-client'],1)
    checks['missing_owner_refused']=run(tmp,[candidate,'--fixture','0'*16],1)
    require('拒绝' in checks['direct_path_refused'] and '缺少专用工作目录' in checks['missing_owner_refused'],'entry policy')
    print(checks,flush=True)
    return candidate,checks
def bundle(candidate):
    files={n:(HERE/n).read_bytes() for n in ('lab_runner.py','lab_copy.py','lab-base-70938.json')}
    files[LAB]=candidate.read_bytes()
    sums=''.join(digest(content)+'  '+name+'\n' for name,content in files.items())
    files['SHA256.txt']=sums.encode('ascii')
    files['离线实验说明.txt']=(HERE/'LAB-5.6.0.md').read_text('utf8').encode('utf-8-sig')
    buf=io.BytesIO()
    with zipfile.ZipFile(buf,'w',compression=zipfile.ZIP_DEFLATED) as z:
        for n,b in files.items():z.writestr(n,b)
    with zipfile.ZipFile(io.BytesIO(buf.getvalue())) as z:
        require(z.testzip() is None and sorted(z.namelist())==sorted(files) and all(z.read(n)==b for n,b in files.items()),'lab zip')
    return buf.getvalue()
