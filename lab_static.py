"""Check packaged IL, workflow constraints and manifests without starting a GUI process."""
from lab_tools import *
import re
get=lambda p:json.loads(p.read_bytes())
read=lambda p:p.read_text('utf-8-sig')
def audit():
    release=next(get(p) for p in out.glob('run-release-*.json') if get(p)['passed'])
    meta=get(out/'package-calls.json')
    data=meta['new']
    checks=[]
    def require(value,label):
        check(value,label);checks.append(label)
    def sites(owner):
        return [i['operand'] for i in data['sites'] if i['method']==owner]
    require(sha(out/release['zip'])==release['zip_sha256'] and data['exe_sha256']==release['exe_sha256'],'archive, release and static program agree')
    with zipfile.ZipFile(out/release['zip']) as z:
        name=next(s for s in z.namelist() if s.endswith('.exe'))
        exe=z.read(name)
        require(len(z.namelist())==2 and z.testzip() is None and hashlib.sha256(exe).hexdigest()==data['exe_sha256'],'one installer, one text file')
        require(z.read('使用说明-5.6.3.txt')==(src/'使用说明-5.6.3.txt').read_bytes(),'notes')
    with zipfile.ZipFile(meta['old']['archive']) as z:
        before=z.read(next(k for k in z.namelist() if k.endswith('.exe')))
        require(exe[-19225356:]==before[-19225356:],'identical base archive to 5.4')
    require(all(sha(src/n)==v for n,v in release['code'].items()) and release['alias_sizes']==sha(src/'AliasSizes.gz'),'all shipped source files and hints')
    require(release['gui_runs']==0 and not any(token in exe[:release['stub']] for token in [b'LabPlay',b'TrialHost',b'AssertLabFixture',b'ForceBusy',b'EnableNativeLab']),'no fixture code in player binary')
    require([s['method'] for s in data['sites'] if s['operand']=='Process.Start']==['DesktopPlay.Verify','DesktopPlay.Open'],'only verify and explicit start adapters')
    require([s['method'] for s in data['sites'] if s['operand']=='Installer.StartSelected']==['Installer.Run'],'start is isolated')
    require('Installer.PlaySelected' in sites('Installer.StartSelected'),'production route')
    native=sites('Installer.PlaySelected')
    require(native.index('PlayHost.Verify')<native.index('Installer.PrepareProfile')<native.index(r'-config OctoCN_Community563\zhCN.wtf')<native.index('PlayHost.Open'),'verify, prepare, direct launch order')
    require('Installer.OpenOfficial' in native and 'PlayHost.Open' in sites('Installer.OpenOfficial'),'official fallback route')
    require('Installer.SaveProfile' in sites('Installer.InstallWithPinnedBase') and 'Installer.StartSelected' not in sites('Installer.InstallWithPinnedBase'),'install does not dispatch game')
    require(any(s['operand']=='Installer.ChooseAutomatically' and 'Operate' in s['method'] for s in data['sites']),'automatic selection from window')
    w=read(src/'Window.cs')
    require('dual.Checked' not in w and '原生简中实验' not in w and 'app.ChooseAutomatically(mode,op=="install")' in w,'no locale selector')
    require('mode==EntryMode.Active ? "play"' in w and 'command == "--play" && mode==EntryMode.Active' in w,'active only')
    require('if(op=="restore" && MessageBox.Show' in w and 'if ((op == "restore" || op == "install")' not in w,'one-click fresh workflow')
    require('_forever_/WTF/OctoCN_Community563/zhCN.wtf' in sites('Installer.PrepareProfile') and 'Installer.ProfileData' in sites('Installer.PrepareProfile'),'dedicated profile path')
    run=read(src/'Install.cs')
    require('if(action=="play"){' in run and 'StartSelected();' in run and 'if(ManageShortcut)' in run,'explicit launch branch')
    l=read(src/'Launch.cs')
    reference=get(Path(os.environ['P4'])/'before.json')['checks']
    for key,path in [('WowDigest','_forever_/Wow.exe'),('VerifyDigest','_piece/svptr-install.exe'),('LauncherDigest','program/OctoLauncher.exe')]:
        require(re.search(key+'="([^"]+)"',l)[1]==reference[path],'recorded program '+key)
    require('Atomic(LaunchProfile,data,file==dest)' in l and 'Atomic(Wtf,' not in l,'default profile is not written')
    require('if(dispatched)' in l and 'if(!Started)OpenOfficial' in l,'do not open second client')
    require('child.WaitForExit(40000)' in l and 'child.ExitCode==0' in l,'component verification must succeed')
    require('UseShellExecute=false' in l and 'Type.GetTypeFromProgID("WScript.Shell")' in l and '"CreateShortcut"' in l,'process and optional link creation')
    record=dict(release=release['zip'],program_sha256=data['exe_sha256'],il_methods=data['methods'],checks=checks,gui_launches=0,real_GetLocale=None)
    write(out/'static-audit.json',record)
    print(len(checks),'checks, methods',data['methods'])
if __name__=='__main__':audit()
