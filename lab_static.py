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
        require(z.read('使用说明-5.6.5.txt')==(src/'使用说明-5.6.5.txt').read_bytes(),'notes')
    with zipfile.ZipFile(meta['old']['archive']) as z:
        before=z.read(next(k for k in z.namelist() if k.endswith('.exe')))
        require(exe[-19225356:]==before[-19225356:],'identical base archive to 5.4')
    require(all(sha(src/n)==v for n,v in release['code'].items()) and release['alias_sizes']==sha(src/'AliasSizes.gz'),'all shipped source files and hints')
    require(release['gui_runs']==0 and not any(token in exe[:release['stub']] for token in [b'LabPlay',b'TrialHost',b'AssertLabFixture',b'ForceBusy',b'EnableNativeLab']),'no fixture code in player binary')
    require([s['method'] for s in data['sites'] if s['operand']=='Process.Start']==['DesktopPlay.Open'],'one process start in explicit launcher adapter')
    require([s['method'] for s in data['sites'] if s['operand']=='Installer.StartSelected']==['Installer.Run'],'start is isolated')
    require('Installer.PlaySelected' in sites('Installer.StartSelected'),'production route')
    require('Installer.PlayCore' in sites('Installer.PlaySelected'),'tracked dispatch')
    native=sites('Installer.PlayCore')
    require(native.index("PlayHost.Resident")<native.index("PlayHost.Trusted")<native.index("PlayHost.Open") and native.count("PlayHost.Open")==1,"resident, trust, official")
    require(not any(str(k["operand"]).startswith(("-config ", "Installer.PrepareProfile","Installer.SaveProfile","PlayHost.Verify","Installer.OpenOfficial")) for k in data["sites"]),"no direct path")
    require('Installer.StartSelected' not in sites('Installer.InstallWithPinnedBase'),'install does not dispatch game')
    require(any(s['operand']=='Installer.ChooseAutomatically' and 'Operate' in s['method'] for s in data['sites']),'automatic selection from window')
    w=read(src/'Window.cs')
    require('dual.Checked' not in w and '原生简中实验' not in w and 'app.ChooseAutomatically(mode,op=="install")' in w,'no locale selector')
    require('mode==EntryMode.Active ? (offerEntry?"entry":"play")' in w and 'command == "--play" && mode==EntryMode.Active' in w,'active only')
    require('if(op=="restore" && MessageBox.Show' in w and 'if ((op == "restore" || op == "install")' not in w,'one-click fresh workflow')
    run=read(src/'Install.cs')
    require('if(action=="play"){' in run and 'StartSelected();' in run and 'if(ManageShortcut)' in run,'explicit launch branch')
    l=read(src/'Launch.cs')
    reference=get(Path(os.environ['P4'])/'before.json')['checks']
    require(re.search('LauncherDigest="([^"]+)"',l)[1]==reference['program/OctoLauncher.exe'],'recorded launcher')
    require(all(k not in l for k in ('Wow.exe','svptr-install','-config','Wtf','WaitForExit','PrepareProfile')),'no direct start, verifier, waits or game preferences')
    require('new ProcessStartInfo(exe){WorkingDirectory=dir,UseShellExecute=false}' in l and 'Path.GetFileName(exe),"OctoLauncher.exe"' in l,'launcher only, no args')
    require('UseShellExecute=false' in l and 'Type.GetTypeFromProgID("WScript.Shell")' in l and '"CreateShortcut"' in l,'process and optional link creation')
    entry=read(src/'PlayEntry.cs')
    require('Installer.InstallProgram' in sites('Installer.ManageLink') and 'Installer.ReadStubAndVerifyPayload' in sites('Installer.InstallProgram'),'standalone extracted only after payload verification')
    require('Installer.PlayFromRoot' in sites('Window.Main') and 'Installer.Run' in sites('Installer.PlayFromRoot'),'standalone startup')
    require('Installer.OwnedEntry' in sites('Installer.PlayFromRoot') and 'Installer.OwnedEntry' in sites('Installer.ForgetEntry'),'receipt guard')
    require('PlayHost.Desktop' in sites('Installer.ManageLink') and 'PlayHost.Link' in sites('Installer.ManageLink') and 'DesktopDirectory' in l,'desktop link')
    require('host.Link(tmp,P(PlayFile),Root)' in entry and '启动无限.exe' in entry and '启动无限.lnk' in entry,'no unpack path required')
    require('Installer.SaveVolumes' not in native and 'Installer.CheckGenerations' not in native and 'runtimeLocale=unverified' in l,'no pre-play scan or runtime claim')
    require('Installer.IsolateTooltip' in [x['operand'] for x in data['sites']] and 'Installer.TipParts' in sites('Installer.IsolateTooltip'),'split provider')
    record=dict(release=release['zip'],program_sha256=data['exe_sha256'],il_methods=data['methods'],checks=checks,gui_launches=0,real_GetLocale=None)
    write(out/'static-audit.json',record)
    print(len(checks),'checks, methods',data['methods'])
if __name__=='__main__':audit()
