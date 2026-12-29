"""Offline release checks. Does not invoke the installer, game or any forms."""
from lab_tools import *
def release_rec(folder):
    return next(x for p in sorted(folder.glob('run-release-*.json'),key=lambda f:f.stat().st_mtime,reverse=True)
        if (x:=json.loads(p.read_bytes()))['passed'] and x['cleaned'] and (folder/x['zip']).is_file()
        and sha(folder/x['zip'])==x['zip_sha256'])
release=release_rec(out)
old=src.parent.parent/'outputs/OctoCN-5.6.5-01a2b503'
previous=release_rec(old)
def packaged(folder,info):
    with zipfile.ZipFile(folder/info['zip']) as z:
        check(z.testzip() is None and len(z.namelist())==2,'zip entries or crc')
        blob=z.read(next(k for k in z.namelist() if k.endswith('.exe')))
        check(hashlib.sha256(blob).hexdigest()==info['exe_sha256'],'package')
        return blob
blob=packaged(out,release)
origin=packaged(old,previous)
check(blob[release['stub']:]==origin[previous['stub']:] and
      release['rule_hash']==previous['rule_hash'] and release['alias_sizes']==previous['alias_sizes'],'resource mismatch')
check(release['contracts']=='PASS 44' and release['gui_runs']==0,'release verification')
for k,v in release['code'].items():check(sha(src/k)==v,k)
changed=sorted(n for n in release['code'] if release['code'][n]!=previous['code'].get(n))
check(set(changed)==set('Launch.cs Window.cs Language.cs Install.cs Difference.cs Ownership.cs PlayEntry.cs LoginWindow.cs LoginStore.cs LoginTarget.cs'.split()),'unexpected change')
stored=out/'baseline.json'
if stored.exists():
    for k,v in json.loads(stored.read_bytes()).items():
        check(sha(src.parent/'OctoCN-5.6.5'/k)==v,'original changed '+k)
newcode='\n'.join((src/k).read_text('utf8') for k in ['LoginWindow.cs','LoginStore.cs','LoginTarget.cs'])
for banned in ['Process.Start(', 'cmd.exe', 'Powershell.exe', 'svptr-install','-config ', 'Clipboard.', 'SetForegroundWindow',
               'WriteProcessMemory', 'SendKeys', 'SendInput', 'SetCursorPos', 'GetAsyncKeyState', 'Config.wtf',
               'WM_KEYDOWN', 'VK_RETURN','DataProtectionScope.LocalMachine','HttpClient','WebRequest','WebClient']:
    check(banned.lower() not in newcode.lower(), 'unexpected call '+banned)
check(newcode.count('SendMessageTimeoutW(')==2 and 'SendMessageTimeoutW(active.Window,0x102,' in newcode,'only targeted WM_CHAR')
check(all(k in blob[:release['stub']] for k in [b'LoginBook',b'LoginWindow',b'LoginSequence',b'LoginTarget',b'LoginState']),'login types')
check(b'LoginTests' not in blob[:release['stub']],'tests in release')
results={}
for label,driver,entry in [('login','LabLogin.cs','LoginTests'),('dispatch','LabOfficial566.cs','Installer'),
                           ('reuse','LabReuse.cs','Installer'),('entry','LabStandalone.cs','Installer')]:
    with stage('final-'+label) as (tmp,m):
        exe=build(tmp,m,src/driver,entry=entry,resources=(label=='entry'))
        check(m['code']==release['code'],'different code')
        if label=='entry':
            check(m['rule_hash']==release['rule_hash'],'rule source')
            (tmp/'candidate.pkg').write_bytes(blob)
        if label=='reuse':
            coverage=json.loads((old/'dual-coverage.json').read_bytes())['art']['plans']
            for dest,suffix in [('pair.txt','-2-zhCN.txt'),('single.txt','-1-enUS.txt')]:
                name,h=next((k,v) for k,v in coverage.items() if k.endswith(suffix))
                shutil.copyfile(old/name,tmp/dest)
                check(sha(tmp/dest)==h,'archived plan')
                m[name]=h
        m['result']=run(tmp,[exe]).strip()
        results[label]=m['result'].splitlines()
        print(label,results[label][-1],flush=True)
        if label=='login':check(results[label][-1]=='TOTAL 72','login')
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
    untested=['real launcher','login window and hotkeys','real account input and submission','runtime locale',
        'installed player data','game display','reboot','#121','#141']))
print('Verified archive and 5.6.5 compatibility. Temp paths absent:',len(cleanup))

