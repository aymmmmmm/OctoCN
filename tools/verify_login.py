"""Offline release checks. Does not invoke the installer, game or any forms."""
from lab_tools import *
def release_rec(folder):
    return next(x for p in sorted(folder.glob('run-release-*.json'),key=lambda f:f.stat().st_mtime,reverse=True)
        if (x:=json.loads(p.read_bytes()))['passed'] and x['cleaned'] and (folder/x['zip']).is_file()
        and sha(folder/x['zip'])==x['zip_sha256'])
release=release_rec(out)
plans=legacy_plans()
previous=baseline()['5.6.7']
check(set(previous['code']).issubset(release['code']),'production file removed')
def packaged(folder,info,legacy=False):
    with zipfile.ZipFile(folder/info['zip']) as z:
        check(z.testzip() is None and len(z.namelist())==(2 if legacy else 4),'zip entries or crc')
        blob=z.read(next(k for k in z.namelist() if k.endswith('.exe')))
        check(hashlib.sha256(blob).hexdigest()==info['exe_sha256'],'package')
        return blob
blob=packaged(out,release)
if os.environ.get('OCTOCN_ARCHIVE_567'):
    prior=Path(os.environ['OCTOCN_ARCHIVE_567']).resolve()
    archive_rec=release_rec(prior)
    check(all(archive_rec[k]==v for k,v in previous.items()),'5.6.7 release record')
    origin=packaged(prior,archive_rec,legacy=True)
    check(blob[release['stub']:]==origin[previous['stub']:],'5.6.7 payload bytes')
check((out/Path(release['zip']).with_suffix('.exe')).read_bytes()==blob,'standalone not the same build')
with zipfile.ZipFile(out/release['zip']) as z:
    guide=DOCS/'guide'/'OctoCN-玩家图文指南.html'
    check(z.read(guide.name)==guide.read_bytes(),'illustrated guide')
    check(z.read('SHA256.txt').decode().split()==[release['exe_sha256'],Path(release['zip']).with_suffix('.exe').name],'included checksum')
    check(z.read('使用说明-5.7.1.txt')==(DOCS/'使用说明-5.7.1.txt').read_bytes(),'notes')
def latest(label):
    return next(x for p in sorted(out.glob('run-'+label+'-*.json'),key=lambda f:f.stat().st_mtime,reverse=True)
            if (x:=json.loads(p.read_bytes()))['passed'] and x['cleaned'])
text_run=latest('text')
books=latest('accounts')
recovery={}
for case in ('R2Cases','R3Cases','LabFaults','casc-phases'):
    rec=latest(case)
    check(rec['code']==release['code'] and rec['rule_hash']==release['rule_hash'],'recovery build mismatch')
    recovery[case]=rec['result']
check(text_run['rule_hash']==release['rule_hash'] and text_run['code']==release['code'] and
      sha(out/'matrix.csv')==text_run['matrix_sha'],'packaged Lua verification')
check(books['570']==books['567']==release['code'] and books['store567']==previous['code']['LoginStore.cs']
      and books['result']==['567 seed','570 edit','567 read','570 read'],'round trip')
check(hashlib.sha256(blob[release['stub']:]).hexdigest()==previous['payload_sha256'] and
      release['rule_hash']==json.loads((FIXTURES/'localization570.json').read_bytes())['rule_hash'] and release['alias_sizes']==previous['alias_sizes'],'resource mismatch')
check(release['contracts']=='PASS 103' and release['gui_runs']==0,'release verification')
for k,v in release['code'].items():check(sha(code[k])==v,k)
changed=sorted(n for n in release['code'] if release['code'][n]!=previous['code'].get(n))
check(set(changed)==set('Launch.cs Window.cs Language.cs Install.cs Schema.cs Difference.cs Ownership.cs PlayEntry.cs LoginWindow.cs LoginTarget.cs Profiles.cs LoginStore.cs AccountsView.cs Draw.cs Hub.cs Guide.cs Pages.cs Session.cs Input.cs TaskRunner.cs Desktop.cs QuickLogin.cs QuickTarget.cs CascBuilders.cs CascEngine.cs Diagnostics.cs DualLocale.cs Guard557.cs LocaleOptions.cs NativeTables.cs Updates.cs NativeAssets.cs NativeProjection.cs Resources.cs Legacy54.cs SwitchJournal.cs Workflow.cs'.split()),'unexpected change')
adapter=code['QuickTarget.cs'].read_text('utf8')
check(adapter.count('SetForegroundWindow')==2 and
      'if(!activated && foreground==owner && request.Active)' in adapter and
      adapter.count('SetForegroundWindow(point.Window);')==1, 'only hand off the launcher to its selected game')
check(adapter.count('submit.Invoke();')==1 and 'password.Current.IsPassword' in adapter and
      'FinalCheck(expectedName);' in adapter and 'secret.Current.Value' not in adapter, 'guarded UI Automation')
newcode='\n'.join(code[k].read_text('utf8') for k in ['LoginWindow.cs','LoginStore.cs','LoginTarget.cs','Input.cs','Desktop.cs','Profiles.cs','QuickLogin.cs'])
check('SetForegroundWindow' not in newcode,'no other foreground changes')
newcode+='\n'+adapter
for banned in ['Process.Start(', 'cmd.exe', 'Powershell.exe', 'svptr-install','-config ', 'Clipboard.', 'PostMessage', 'keybd_event', 'mouse_event',
               'WriteProcessMemory', 'SendKeys', 'SendInput', 'SetCursorPos', 'GetAsyncKeyState', 'Config.wtf',
               'WM_KEYDOWN', 'VK_RETURN','DataProtectionScope.LocalMachine','HttpClient','WebRequest','WebClient']:
    check(banned.lower() not in newcode.lower(), 'unexpected call '+banned)
check(newcode.count('SendMessageTimeoutW(')==2 and 'SendMessageTimeoutW(active.Window,0x102,' in newcode,'only targeted WM_CHAR')
check(all(k in blob[:release['stub']] for k in [b'LoginBook',b'Window',b'Hub',b'Guide',b'Profiles',b'LoginSequence',b'LoginTarget',b'LoginState',b'QuickLogin',b'QuickForm']),'login types')
header=blob[:release['stub']]
check(not any(s in header for s in [b'LoginTests',b'Mock567',b'FixtureCommand',b'LocalPreferenceFixture.exe']),'tests in release')
check(all(s in header for s in [b'ClientTextPreference',b'PreferForever',b'RequestOfficialLaunch',b'OfficialCommand',b'LaunchOfficial']),'direct launch path missing')
check(release['release_compile']=='' and release['contract_compile']=='','release warnings')
upstream=Path(os.environ['OCTOCN_FEED_ARCHIVE']) if os.environ.get('OCTOCN_FEED_ARCHIVE') else None
if upstream and (upstream/'production.json').is_file():
    record=upstream/'production.json'
    digest=json.loads(record.read_bytes())['component'][0]['sha256']
    check(digest in code['ForeverLaunch.cs'].read_text('utf8'),'version reference')
results={}
for label,driver,entry in [('forever','LabForever567.cs','Installer'),('login','LabLogin.cs','LoginTests'),('quick','LabQuickLogin.cs','QuickLoginTests'),('unified','LabUnified.cs','UnifiedTests'),('dispatch','LabOfficial566.cs','Installer'),
                           ('reuse','LabReuse.cs','Installer'),('entry','LabStandalone.cs','Installer')]:
    with stage('final-'+label) as (tmp,m):
        exe=build(tmp,m,CS_TESTS/driver,entry=entry,resources=(label=='entry'),dual_test=(label=='forever'))
        check(m['code']==release['code'],'different code')
        if label=='entry':
            check(m['rule_hash']==release['rule_hash'],'rule source')
            (tmp/'candidate.pkg').write_bytes(blob)
        if label=='forever':
            compiler=Path(os.environ['WINDIR'])/'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
            m['fixture_hash']=sha(CS_TESTS/'LabCommandFixture.cs')
            m['fixture_compile']=run(tmp,[compiler,'/nologo','/platform:x64','/codepage:65001','/out:LocalPreferenceFixture.exe',CS_TESTS/'LabCommandFixture.cs'])
        if label in ('reuse','forever'):
            for dest,suffix in [('pair.txt','-2-zhCN.txt'),('single.txt','-1-enUS.txt')]:
                name,= [name for name in plans if name.endswith(suffix)]
                (tmp/dest).write_bytes(plans[name])
                m[name]=sha(tmp/dest)
                check(m[name]==baseline()['5.6.5'][name],'archived plan')
        m['result']=run(tmp,[exe]).strip()
        if label=='unified':
            for image in ['Home','Editor','Clients','Patch','Settings','Help','Groups','Confirm']:
                shutil.copyfile(tmp/(image+'.png'),out/(image+'.png'))
        results[label]=m['result'].splitlines()
        print(label,results[label][-1],flush=True)
        if label=='forever':check(results[label][-1]=='TOTAL 193','preference and launch')
        if label=='login':check(results[label][-1]=='TOTAL 75','login')
        if label=='quick':check(results[label][-1]=='TOTAL 37','quick login')
        if label=='unified':check(results[label][-1].startswith('TOTAL ') and int(results[label][-1].split()[-1])>4000,'unified coverage')
        if label=='entry':check(results[label][-1]=='TOTAL 15','entry')
        if label=='dispatch':check(len(results[label])==7,'dispatch count')
        if label=='reuse':check('13479+14017' in m['result'] and 'damaged pair rejected' in m['result'],'archive')
cleanup=[]
for f in out.glob('run-*.json'):
    item=json.loads(f.read_bytes())
    check(item['cleaned'] and not Path(item['temp']).exists(),f.name)
    cleanup.append({'record':f.name,'temporary':item['temp'],'absent':True})
write(out/'verified.json',dict(package=release['zip'],sha256=release['zip_sha256'],payloadBytes=release['payload'],
    payloadSHA256=release['payload_sha256'],tooltipRules=release['rule_hash'],fontAndTextureAliases=release['alias_sizes'],
    changed=changed,contracts=release['contracts'],results=results,cleanup=cleanup,
    exeSHA256=release['exe_sha256'],accountRoundtrip=books['result'],recovery=recovery,
    lua={k:text_run[k] for k in ['matrix','matrix_sha','templates','provider','display','disabled','tooltip','locale','dictionary','host']},
    untested=['real launcher','login window and hotkeys','real account input and submission','runtime locale',
        'installed player data','game display','reboot','#121','#141']))
print('Verified archive and 5.6.7 payload and 5.6.5 manifest compatibility. Temp paths absent:',len(cleanup))

