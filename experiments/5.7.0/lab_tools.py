"""Reusable Windows-only test build and per-run cleanup. No executable is run from a game tree."""
import json,os,shutil,subprocess,tempfile,uuid,zipfile,zlib,hashlib,sys
from pathlib import Path
from contextlib import contextmanager
from lab_copy import check,plain,validated,sha
src=Path(__file__).resolve().parent
out=Path(os.environ.get('OCTOCN_AUDIT',src/'dist'/'lab')).resolve()
out.mkdir(exist_ok=True,parents=True)
def fixture():
    d=json.loads((out/'isolation.json').read_bytes())
    tmp=validated(d)
    root=tmp/'original'
    check(d['ready'] and not d['cleaned'] and plain(root) and (root/'.octo-forever').read_bytes()==b'fixture' and (root/'_forever_'/'Wow.exe').read_bytes()==b'fixture','needs isolated sample')
    check(not (root/'_forever_'/'WTF').exists() and not (root/'_forever_'/'Interface').exists(),'never run on live files')
    for rel,h in d['originals'].items():
        if rel=='.build.info' or rel.endswith('.idx'):check(sha(root.parent/'reference'/rel)==h,'reference integrity')
    return root

def write(record,meta):
    record.write_text(json.dumps(meta,ensure_ascii=False,indent=2),encoding='utf8')

def run(tmp,cmd,timeout=1800):
    a=subprocess.run(cmd,cwd=tmp,capture_output=True,creationflags=subprocess.CREATE_NO_WINDOW,timeout=timeout)
    x=(a.stdout+a.stderr).decode('utf8','replace').replace('\r\n','\n')
    if a.returncode:print(x[:1500],x[-1600:],flush=True);a.check_returncode()
    return x

@contextmanager
def stage(label):
    token=uuid.uuid4().hex[:12]
    root=Path(tempfile.gettempdir()).resolve()
    tmp=root/('Octo56-audit-'+token);tmp.mkdir()
    (tmp/'.owner').write_text(token)
    m=dict(stage=label,temp=str(tmp),passed=False,cleaned=False)
    record=out/('run-'+label+'-'+token+'.json')
    write(record,m)
    try:
        yield tmp,m
        m['passed']=True
    except Exception as ex:
        m['error']=str(ex)
        raise
    finally:
        write(record,m)
        check(tmp.parent==root and tmp.name=='Octo56-audit-'+token and plain(tmp) and (tmp/'.owner').read_text()==token and all(plain(x) for x in tmp.rglob('*')),'unsafe cleanup')
        shutil.rmtree(tmp);m['cleaned']=not tmp.exists();write(record,m)
        print(record.name,'cleaned',m['cleaned'],flush=True)

def artwork(source):
    return ['/resource:'+str(source/'art'/n)+','+k for k,n in {
        'left':'128-goldredbutton-left__34044.png','right':'128-goldredbutton-right__34047.png',
        'center':'_128-goldredbutton-center__34052.png','close':'redbutton-exit-2x__16908.png','brand':'logo-wow-forever__43500.png'}.items()]
def build(tmp,m,driver,entry='Installer',source=src,additional=(),resources=True,lab=True,dual_test=False):
    lock=json.loads((source/'payload.lock.json').read_bytes()); meta=lock['payload_meta']
    z=Path(os.environ['OCTOCN_INPUT'])/lock['zip_name']
    check(sha(z)==lock['zip_sha256'],'private archive')
    with zipfile.ZipFile(z) as arc:exe=arc.read(lock['exe_name'])
    digest=lambda b:hashlib.sha256(b).hexdigest()
    check(digest(exe)==lock['exe_sha256'],'source exe')
    payload=exe[-meta['payload_bytes']:]
    check(digest(payload)==meta['payload_sha256'],'payload')
    raw=zlib.decompress(payload[48+meta['compat_names_packed']+40:],-15)
    check(digest(raw)==meta['native_uncompressed_sha256'],'decoded payload')
    for filename,data in [('payload.bin',raw),('fixture.pkg',exe)]:
        path=tmp/filename
        if path.exists():check(sha(path)==digest(data),'fixture changed '+filename)
        else:
            with path.open('xb') as f:f.write(data)
    sys.path.insert(0,str(source))
    if resources:
        for mod in ('compile_spells','spell_templates'):sys.modules.pop(mod,None)
        import compile_spells
        check(Path(compile_spells.__file__).resolve().parent==source.resolve(),'wrong language pack')
        pack,stats=compile_spells.compile_pack({})
        (tmp/'Tooltip556.gz').write_bytes(pack)
        rh=m['rule_hash']=stats['sha256']
    else:rh='0'*64
    names=[p.name for p in sorted(source.glob('*.cs')) if not p.name.endswith('Cases.cs') and p.name not in ['Phases.cs','Recovery.cs'] and not p.name.startswith('Lab')]
    names.sort()
    m['code']={n:sha(source/n) for n in names};m['driver']=sha(driver)
    composite=digest(''.join(m['code'].values()).encode())
    (tmp/'Map.cs').write_text('internal static class Map { public const long PayloadSize=%dL; public const string PayloadSha256="%s",CompatNamesSha256="%s",RulesHash="%s",CodeHash="%s"; } internal class Test { public static bool SyntheticRecoveryMode=false,ForceBusy=false,LowSpace=false;public static string ReadOnlyBaseDataDir=null;}'%(len(payload),digest(payload),meta['compat_names_sha256'],rh,composite))
    csc=Path(os.environ['WINDIR'])/'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    cmd=[csc,'/nologo','/optimize+','/platform:x64','/codepage:65001','/define:TEST,OFFLINE_LAB','/main:'+entry,'/out:lab.exe','/r:System.Security.dll','/r:System.Runtime.Serialization.dll','/r:System.IO.Compression.dll','/r:System.Windows.Forms.dll','/r:System.Drawing.dll']
    if dual_test:cmd[cmd.index('/define:TEST,OFFLINE_LAB')]='/define:TEST,DUAL_LOCALE'
    elif not lab:cmd[cmd.index('/define:TEST,OFFLINE_LAB')]='/define:TEST'
    if (source/'AliasSizes.gz').is_file():
        m['alias_sizes']=sha(source/'AliasSizes.gz')
        cmd.append('/resource:'+str(source/'AliasSizes.gz')+',AliasSizes.gz')
    if resources:cmd.append('/resource:Tooltip556.gz,Tooltip556.gz')
    ui=artwork(source) if (source/'AccountsView.cs').exists() else []
    m['compiler']=run(tmp,cmd+ui+['Map.cs',driver,*additional,*[source/n for n in names]])
    return tmp/'lab.exe'
