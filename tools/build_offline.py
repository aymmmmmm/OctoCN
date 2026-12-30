"""Compile x64 without running Windows Forms. Only a console test driver is executed."""
from lab_tools import *
def produce(publish):
    with stage('release' if publish else 'contract') as (tmp,m):
        driver=CS_TESTS/'LabContract.cs'
        build(tmp,m,driver)
        # Reuse the exact code/payload/rules of the offline installer.
        map_path=tmp/'Map.cs'
        source=map_path.read_text(encoding='utf-8')
        check(source.count(' internal class Test')==1,'test driver boundary')
        map_path.write_text(source.split(' internal class Test')[0],encoding='utf-8')
        csc=Path(os.environ['WINDIR'])/'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
        names=[code[n] for n in m['code']]
        flags=[csc,'/nologo','/optimize+','/codepage:65001','/platform:x64','/define:DUAL_LOCALE',
          '/r:System.Security.dll','/r:System.Runtime.Serialization.dll','/r:System.IO.Compression.dll','/r:System.Windows.Forms.dll','/r:System.Drawing.dll',
          '/resource:Tooltip556.gz,Tooltip556.gz','/resource:'+str(DATA/'AliasSizes.gz')+',AliasSizes.gz']
        # The desktop adapter uses .NET Framework UI Automation, never a bundled DLL.
        for name in ('WindowsBase.dll','UIAutomationTypes.dll','UIAutomationClient.dll'):
            path=next((folder/name for folder in (csc.parent/'WPF',csc.parent) if (folder/name).is_file()),None)
            check(path is not None,'Missing .NET Framework reference: '+name)
            flags.append('/r:'+str(path))
        flags+=artwork()
        import struct
        png=(ASSETS/'Icon-WoW__10778.png').read_bytes()
        (tmp/'brand.ico').write_bytes(struct.pack('<HHHBBBBHHII',0,1,1,75,72,0,0,1,32,len(png),22)+png)
        m['flags']=[str(x) for x in flags[1:]]
        m['contract_compile']=run(tmp,[*flags,'/main:Installer','/out:contract.exe',map_path,driver,*names])
        m['contracts']=run(tmp,[tmp/'contract.exe']).strip()
        print(m['contracts'])
        check(m['contracts'].startswith('PASS '),'release contracts')
        basename='OctoCN-5.7.0-Localization-Preview.3-x64'
        stub=tmp/(basename+'.exe')
        m['release_compile']=run(tmp,[*flags,'/target:winexe','/win32icon:brand.ico','/out:'+str(stub),'/win32manifest:'+str(SRC/'app.manifest'),map_path,*names])
        descriptor=json.loads((DATA/'payload.lock.json').read_bytes())['payload_meta']
        payload=(tmp/'fixture.pkg').read_bytes()[-descriptor['payload_bytes']:]
        header=stub.read_bytes()
        check(0<len(header)<3145728 and header[:2]==b'MZ','stub')
        check(all(t not in header for t in (b'EnableNativeLab',b'AssertLabFixture',b'ForceBusy',b'SyntheticRecoveryMode',b'LabContract')),'test escape')
        check(all(t in header for t in (b'PairArt',b'RootBuilder',b'InstallSelected',b'Idle',b'CheckLocks',b'PlayCore',b'VerifyAliases',b'VerifyBindings',b'RecoverSwitch')),'production coverage')
        m.update(stub=len(header),payload=len(payload),manifest=sha(SRC/'app.manifest'),payload_sha256=hashlib.sha256(payload).hexdigest(),gui_runs=0)
        check(m['payload_sha256']==descriptor['payload_sha256'],'input')
        if publish:
            notes=DOCS/'使用说明-5.7.0.txt'
            guide=DOCS/'guide'/'OctoCN-玩家图文指南.html'
            package=tmp/(basename+'.zip')
            with zipfile.ZipFile(package,'x',compression=zipfile.ZIP_DEFLATED) as z:
                z.writestr(stub.name,header+payload)
                z.write(notes,notes.name)
                z.write(guide,guide.name)
                z.writestr('SHA256.txt',hashlib.sha256(header+payload).hexdigest()+'  '+stub.name+'\n')
            with zipfile.ZipFile(package) as z:
                check(z.testzip()==None and z.read(stub.name)==header+payload and z.read(notes.name)==notes.read_bytes() and z.read(guide.name)==guide.read_bytes(),'zip verification')
            m.update(zip=package.name,zip_sha256=sha(package),exe_sha256=hashlib.sha256(header+payload).hexdigest())
            with (out/package.name).open('xb') as f:f.write(package.read_bytes())
            check(sha(out/package.name)==m['zip_sha256'],'final package')
            with (out/stub.name).open('xb') as f:f.write(header+payload)
            check(sha(out/stub.name)==m['exe_sha256'],'final exe')
            print(package.name,m['zip_sha256'])
if __name__=='__main__':
    check(sys.argv[1:] in ([],['--package']),'optional --package')
    produce('--package' in sys.argv)
