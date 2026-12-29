"""Compile x64 without running Windows Forms. Only a console test driver is executed."""
from lab_tools import *
def produce(publish):
    with stage('release' if publish else 'contract') as (tmp,m):
        driver=src/'LabContract.cs'
        build(tmp,m,driver)
        # Reuse the exact code/payload/rules of the offline installer.
        path=tmp/'Map.cs'
        path.write_text(path.read_text().split(' internal class Test')[0])
        csc=Path(os.environ['WINDIR'])/'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
        names=[src/n for n in m['code']]
        flags=[csc,'/nologo','/optimize+','/codepage:65001','/platform:x64','/define:DUAL_LOCALE',
          '/r:System.Security.dll','/r:System.IO.Compression.dll','/r:System.Windows.Forms.dll','/r:System.Drawing.dll',
          '/resource:Tooltip556.gz,Tooltip556.gz','/resource:'+str(src/'AliasSizes.gz')+',AliasSizes.gz']
        m['flags']=[str(x) for x in flags[1:]]
        m['contract_compile']=run(tmp,[*flags,'/main:Installer','/out:contract.exe',path,driver,*names])
        m['contracts']=run(tmp,[tmp/'contract.exe']).strip()
        print(m['contracts'])
        check(m['contracts'].startswith('PASS '),'release contracts')
        basename='OctoCN-5.6.4-Dual-Experimental-x64'
        stub=tmp/(basename+'.exe')
        m['release_compile']=run(tmp,[*flags,'/target:winexe','/out:'+str(stub),'/win32manifest:'+str(src/'app.manifest'),path,*names])
        descriptor=json.loads((src/'payload.lock.json').read_bytes())['payload_meta']
        payload=(tmp/'fixture.pkg').read_bytes()[-descriptor['payload_bytes']:]
        header=stub.read_bytes()
        check(0<len(header)<3145728 and header[:2]==b'MZ','stub')
        check(all(t not in header for t in (b'EnableNativeLab',b'AssertLabFixture',b'ForceBusy',b'SyntheticRecoveryMode',b'LabContract')),'test escape')
        check(all(t in header for t in (b'PairArt',b'RootBuilder',b'InstallSelected',b'Idle',b'CheckLocks',b'ProfileData',b'VerifyAliases',b'VerifyBindings',b'RecoverSwitch')),'production coverage')
        m.update(stub=len(header),payload=len(payload),manifest=sha(src/'app.manifest'),payload_sha256=hashlib.sha256(payload).hexdigest(),gui_runs=0)
        check(m['payload_sha256']==descriptor['payload_sha256'],'input')
        if publish:
            notes=src/'使用说明-5.6.4.txt'
            package=tmp/(basename+'.zip')
            with zipfile.ZipFile(package,'x',compression=zipfile.ZIP_DEFLATED) as z:
                z.writestr(stub.name,header+payload)
                z.write(notes,notes.name)
            with zipfile.ZipFile(package) as z:
                check(z.testzip()==None and z.read(stub.name)==header+payload and z.read(notes.name)==notes.read_bytes(),'zip verification')
            m.update(zip=package.name,zip_sha256=sha(package),exe_sha256=hashlib.sha256(header+payload).hexdigest())
            with (out/package.name).open('xb') as f:f.write(package.read_bytes())
            check(sha(out/package.name)==m['zip_sha256'],'final package')
            print(package.name,m['zip_sha256'])
if __name__=='__main__':
    check(sys.argv[1:] in ([],['--package']),'optional --package')
    produce('--package' in sys.argv)
