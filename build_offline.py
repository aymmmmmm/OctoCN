"""Code-only release review. Never load game files or launch the GUI."""
from pathlib import Path
import hashlib,json,os,shutil,subprocess,tempfile,uuid,zipfile,zlib
here=Path(__file__).resolve().parent
history=Path(os.environ.get('OCTOCN_R3',here.parent/'OctoCN'))
old=Path(os.environ.get('OCTOCN_INPUT',here/'private'))
out=here/'dist'/'5.6.0-Experimental'
out.mkdir(parents=True,exist_ok=True)
receipt=json.loads((here/'payload.lock.json').read_bytes())
meta=receipt['payload_meta']
def sha(b):return hashlib.sha256(b).hexdigest()
def check(ok):
    if not ok:raise RuntimeError('audit invariant failed')
sources=['CascEngine.cs','CascBuilders.cs','Install.cs','DynamicPatchers.cs','Window.cs']
extra=('NativeAssets.cs','NativeReadback.cs','NativeProjection.cs','NativeRoot.cs','NativeTables.cs','Language.cs','ScriptAnchors.cs','ScriptScopes.cs','Incremental.cs','Workflow.cs','Ownership.cs','Replacement.cs','SwitchJournal.cs')
sources+=list(extra)+['RestoreGuard.cs','Updates.cs','Resources.cs','Schema.cs','Difference.cs','Guard557.cs','Legacy54.cs','Fonts558.cs']
z=old/receipt['zip_name']
if not z.is_file():raise SystemExit('Missing private input. See README.md')
check(sha(z.read_bytes())==receipt['zip_sha256'])
with zipfile.ZipFile(z) as archive:
    check(archive.testzip() is None)
    exe=archive.read(receipt['exe_name'])
check(sha(exe)==receipt['exe_sha256'])
payload=exe[-meta['payload_bytes']:]
check(sha(payload)==meta['payload_sha256'])
offset=48+meta['compat_names_packed']
raw=zlib.decompress(payload[offset+40:],-15)
check(sha(raw)==meta['native_uncompressed_sha256'])
token=uuid.uuid4().hex[:12]
parent=Path(tempfile.gettempdir()).resolve()
tmp=parent/('octocn-code-'+token)
tmp.mkdir()
(tmp/'.owner').write_text(token)
result=dict(archive=receipt['zip_sha256'],temp=str(tmp),mode='synthetic only',passed_baseline=False)
report=out/('code-review-'+token+'.json')
try:
    import compile_spells,build_lab
    audit={}
    pack,stats=compile_spells.compile_pack(audit)
    check(stats['talent_nodes']==476 and not stats['talent_missing'])
    check(sha(compile_spells.gzip.decompress(pack))==stats['sha256'])
    (tmp/'Tooltip556.gz').write_bytes(pack)
    result['rules']=stats
    print(stats)
    (tmp/'payload.bin').write_bytes(raw)
    result['code_hash']=sha(''.join(sha((here/n).read_bytes()) for n in sorted(sources)).encode())
    (tmp/'Map.cs').write_text('internal static class Map { public const long PayloadSize=%dL; public const string PayloadSha256="%s",CompatNamesSha256="%s",RulesHash="%s",CodeHash="%s"; }'%(len(payload),sha(payload),meta['compat_names_sha256'],stats['sha256'],result['code_hash']))
    csc=Path(os.environ['WINDIR'])/'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    (tmp/'Test.cs').write_text('internal class Test {public static bool SyntheticRecoveryMode=false,ForceBusy=false,LowSpace=false;public static string ReadOnlyBaseDataDir=null;}')
    def run(file,entry,sub,source_dir=here):
        target=tmp/(entry+'.exe')
        cmd=[csc,'/nologo','/codepage:65001','/optimize+','/platform:x64','/resource:'+str(tmp/'Tooltip556.gz')+',Tooltip556.gz','/define:TEST','/main:'+entry,'/out:'+str(target),'/r:System.Security.dll','/r:System.IO.Compression.dll','/r:System.Windows.Forms.dll','/r:System.Drawing.dll',tmp/'Map.cs',tmp/'Test.cs',file]+[source_dir/n for n in sources if source_dir==here or (source_dir.name=='previous5512' and n not in extra) or n not in extra+("RestoreGuard.cs","Guard557.cs","Legacy54.cs","Fonts558.cs")]
        if entry=='LocaleCases':
            cmd[cmd.index('/define:TEST')]='/define:TEST,OFFLINE_LAB'
            cmd.append(tmp/'loc.cs')
        if entry=='AuditCases':cmd.append(here/'WindowCases.cs')
        subprocess.run(cmd,cwd=tmp,check=True)
        path=tmp/sub/'cases'
        proc=subprocess.run([target,path],cwd=tmp,creationflags=subprocess.CREATE_NO_WINDOW,capture_output=True)
        if proc.returncode:print(proc.stdout.decode('utf8','replace')[-1700:]);print(proc.stderr.decode('utf8','replace')[:950])
        proc.check_returncode()
        return proc.stdout.decode('utf8').splitlines()
    name='OctoCN-5.6.0-Experimental-Guard-Compat-x64.exe'
    stub=tmp/name
    subprocess.run([csc,'/nologo','/codepage:65001','/optimize+','/platform:x64','/resource:'+str(tmp/'Tooltip556.gz')+',Tooltip556.gz','/target:winexe','/out:'+str(stub),'/win32manifest:'+str(here/'app.manifest'),'/r:System.Security.dll','/r:System.IO.Compression.dll','/r:System.Windows.Forms.dll','/r:System.Drawing.dll',tmp/'Map.cs']+[here/n for n in sources],cwd=tmp,check=True)
    new=stub.read_bytes()+payload
    for marker in ('otco-dev0',str(Path.home()),'TextureCases.cs'):
        for encoding in ('utf-8','utf-16le'):check(marker.encode(encoding).lower() not in new.lower())
    result.update(sources={n:sha((here/n).read_bytes()) for n in sources+build_lab.FILES+['app.manifest','TESTING-5.6.0.md','TextureCases.cs','Recovery.cs','Phases.cs','WindowCases.cs','SmartCases.cs','AuditCases.cs','R2Cases.cs','R3Cases.cs','LocaleCases.cs','build_offline.py','Tooltip556.lua','test560.lua','Reviewed560.lua','test556.lua','Display5512.lua','compile_spells.py','spell_templates.py','test_templates.py']},exe_sha256=sha(new))
    (tmp/'fixture.pkg').write_bytes(new)
    lab,checks=build_lab.compile_trial(csc,tmp,sources,tmp/'fixture.pkg',payload,result['code_hash'],stats['sha256'])
    lab_zip=build_lab.bundle(lab)
    result['assemblies']=checks
    result['offline_exe_sha256']=sha(lab.read_bytes())
    if '--packages' in __import__('sys').argv:raise SystemExit(0)
    def locale_tests():
        helper=(here/'Phases.cs').read_text(encoding='utf8').split('    static void Reject(')[0]
        helper=helper.replace('class Phases','class LocaleFixture').replace('static string Make','public static string Make')
        (tmp/'loc.cs').write_text(helper+'}\n',encoding='utf8')
        result['locale']=run(here/'LocaleCases.cs','LocaleCases','locale')
        print(result['locale'],flush=True)
    if '--locale' in __import__('sys').argv:
        locale_tests()
        raise SystemExit(0)
    def r3_tests():
        helper=(here/'Phases.cs').read_text(encoding='utf8').split('    static void Reject(')[0].replace('class Phases','partial class R3Cases')
        (tmp/'R3.cs').write_text(helper+'}\n'+(here/'R3Cases.cs').read_text(encoding='utf8'),encoding='utf8')
        result['r3']=run(tmp/'R3.cs','R3Cases','initialization')
        print(result['r3'],flush=True)
    if '--r3' in __import__('sys').argv:
        r3_tests()
        raise SystemExit(0)
    def r2_tests():
        helper=(here/'Phases.cs').read_text(encoding='utf8').split('    static void Reject(')[0].replace('class Phases','partial class R2Cases')
        (tmp/'R2.cs').write_text(helper+'}\n'+(here/'R2Cases.cs').read_text(encoding='utf8'),encoding='utf8')
        result['r2']=run(tmp/'R2.cs','R2Cases','revision')
        print(result['r2'],flush=True)
    if '--r2' in __import__('sys').argv:
        result['window']=run(here/'WindowCases.cs','WindowCases','ui')
        print(result['window'],flush=True)
        r2_tests()
        raise SystemExit(0)
    def smart_tests():
        helper=(here/'Phases.cs').read_text(encoding='utf8').split('    static void Reject(')[0].replace('class Phases','partial class SmartCases')
        (tmp/'Smart.cs').write_text(helper+'}\ninternal static partial class'+(here/'SmartCases.cs').read_text(encoding='utf8').split('internal static partial class',1)[1],encoding='utf8')
        result['smart']=run(tmp/'Smart.cs','SmartCases','smart')
        print(result['smart'],flush=True)
    if '--smart' in __import__('sys').argv:
        smart_tests()
        raise SystemExit(0)
    locale_tests()
    result['textures']=run(here/'TextureCases.cs','TextureCases','images')
    print(result['textures'],flush=True)
    prior=tmp/'previous5512'
    prior.mkdir()
    result['previous']='4a91f0baf07e39a36ebd59a392df4985e883f157'
    for src in sources:
        if src not in extra:
            (prior/src).write_bytes(subprocess.check_output(['git','show',result['previous']+':'+src],cwd=history))
    snapshot=(here/'Phases.cs').read_text(encoding='utf8').split('    static void Reject(')[0]
    (tmp/'Prior.cs').write_text(snapshot.replace('class Phases','class Prior')+r"""
    public static void Main(string[] args){
        try{
            Assert(File.Exists(".owner") && !Directory.Exists(args[0]),"fixture isolation");
            var root=Make(args[0],1);
            var app=new Installer(root,Path.GetFullPath("fixture.pkg"),null){TextOnly=true,AllowNoDonor=true};
            app.Run("auto");app.VerifyLive();
            Console.WriteLine("OK 5.5.12.2 journal");
        }catch(Exception e){Console.WriteLine(e);Environment.ExitCode=1;}
    }
}
""",encoding="utf8")
    result['prior_install']=run(tmp/'Prior.cs','Prior','prior',prior)
    print(result['prior_install'],flush=True)
    if '--previous' in __import__('sys').argv:raise SystemExit(0)
    helper=snapshot.replace('class Phases','partial class AuditCases')
    (tmp/'Audit.cs').write_text(helper+'}\n'+(here/'AuditCases.cs').read_text(encoding='utf8'),encoding='utf8')
    # These two suites compile different entry points and use distinct mock roots.
    # Join both even on failure before the outer finally verifies and removes tmp.
    from concurrent.futures import ThreadPoolExecutor
    with ThreadPoolExecutor(max_workers=1) as pool:
        extra_suite=None if '--audit' in __import__('sys').argv else pool.submit(r2_tests)
        result['stability']=run(tmp/'Audit.cs','AuditCases','stability')
        print(result['stability'],flush=True)
        if extra_suite is None:raise SystemExit(0)
        extra_suite.result()
    with ThreadPoolExecutor(max_workers=1) as pool:
        init_suite=pool.submit(r3_tests)
        smart_tests()
        init_suite.result()
    result['window']=run(here/'WindowCases.cs','WindowCases','ui')
    print(result['window'],flush=True)
    for state in ('Legacy','Fresh'):
        name_png=state+'-'+token+'.png'
        shutil.copyfile(tmp/(state+'.png'),out/name_png)
    previous=tmp/'native553'
    previous.mkdir()
    baseline='8fdae49e7fce376de3d3913557c633c9d1b075c0'
    for src in sources:
        if src not in extra+('RestoreGuard.cs','Guard557.cs','Legacy54.cs','Fonts558.cs'):
            (previous/src).write_bytes(subprocess.check_output(['git','show',baseline+':'+src],cwd=history))
    fixture=(here/'Phases.cs').read_text(encoding='utf8').split('    static void Reject(')[0].replace('class Phases','class LegacyProbe')
    fixture+=r"""
    public static void Main(string[] args){
        Console.OutputEncoding=new UTF8Encoding(false);
        try{
            string root=Make(args[0],1), dir=root+"/Data/data/",info=root+"/.build.info";
            File.WriteAllText(info,File.ReadAllText(info),new UTF8Encoding(false));
            var before=File.ReadAllBytes(info);
            var indexes=Directory.GetFiles(dir,"*.idx").ToDictionary(f=>f,File.ReadAllBytes);
            byte[] cache=new byte[336];cache[0]=5;
            for(int i=0;i<16;i++)cache[272+4*i]=4;
            File.WriteAllBytes(dir+"shmem",cache);
            var app=new Installer(root,Path.GetFullPath("fixture.pkg"),null){TextOnly=true};
            app.Run("auto");app.VerifyLive();
            Assert(new FileInfo(info).Length==before.Length,"metadata length");
            Assert(Directory.GetFiles(dir,"*.idx").Length==32 && indexes.All(e=>File.ReadAllBytes(e.Key).SequenceEqual(e.Value)),"553 base inventory");
            var active=File.ReadAllBytes(dir+"shmem");
            foreach(var pair in indexes) {
                int b=Convert.ToInt32(Path.GetFileName(pair.Key).Substring(0,2),16);
                Assert(BitConverter.ToInt32(active,272+b*4)==5,"generation");
                // Explicit fault injection, not an observation of the game.
                File.Delete(pair.Key);
            }
            Assert(indexes.Keys.Count(k=>!File.Exists(k))==16,"selection");
            foreach(var pair in indexes)File.WriteAllBytes(pair.Key,pair.Value);
            File.WriteAllBytes(info,before);
            Assert(app.IsSupersededByLauncherUpdate(),"reset");
            Console.WriteLine("553 control: original indexes intact after install; simulated stale generation purge selects 16; simulated shared-piece overwrite resets build");
        }catch(Exception e){Console.WriteLine(e.Message);Environment.ExitCode=1;}
    }
}
"""
    (tmp/'LegacyProbe.cs').write_text(fixture,encoding='utf8')
    result['control']=run(tmp/'LegacyProbe.cs','LegacyProbe','control',previous)
    print(result['control'])
    result['phases']=run(here/'Phases.cs','Phases','phases')
    print(result['phases'])
    result['tooltip']=subprocess.check_output(['lua',here/'test556.lua'],cwd=tmp).decode('utf8').strip()
    print(result['tooltip'])
    result['display']=subprocess.check_output(['lua',here/'test560.lua',here/'Reviewed560.lua'],cwd=tmp).decode('utf8').strip()
    print(result['display'])
    check(result["tooltip"]=="tooltip cases passed 46")
    import test_templates,csv,re
    check(len(audit)==1286)
    result['template_tests']=test_templates.run(audit,tmp)
    print(result['template_tests'],flush=True)
    labels={'full':'完整模板','partial':'部分匹配','missing description':'引用目标缺失','no text':'无可译文本','placeholder or debug':'疑似占位或调试','invalid reference':'无效引用'}
    with (out/'tooltip-5.6.0.csv').open('w',encoding='utf-8-sig',newline='') as f:
        w=csv.writer(f)
        w.writerow(['ID','类型','结果','规则数','原文引用'])
        for (sid,kind),(status,rules,(src,_)) in sorted(audit.items()):
            w.writerow([sid,kind,labels[status],len(rules),' '.join(sorted(set(m[0] for m in re.finditer(r'[$]@spell[a-z]+[0-9]+',src))))])
    if '--fast' in __import__('sys').argv:raise SystemExit(0)
    result['baseline']=run(here/'Recovery.cs','Recovery','standard')
    check(len(result['baseline'])==47)
    result['passed_baseline']=True
    src=(here/'Recovery.cs').read_text(encoding='utf8').replace('class Recovery {','class Probes {')
    src=src.replace('var planLines = new List<string>();','var planLines = new List<string>{"BASEKEY|11111111111111111111111111111111"};')
    src=src[:src.index('        if(foreign) {')]+r"""
        if(name=="partial") {
            Write("Data/data/data.105.part",Bytes("unfinished"));
            var check=typeof(Installer).GetMethod("RootCheck",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance);
            try {check.Invoke(app,null);Console.WriteLine("part_with_build_info: preflight accepted");}
            catch(System.Reflection.TargetInvocationException) {Console.WriteLine("part_with_build_info: rejected");}
            return;
        }
        if(name=="revert") {
            Console.WriteLine("original_metadata: superseded="+app.IsSupersededByLauncherUpdate()+" installed="+app.Installed+" partial="+app.Partial);
            return;
        }
        string path=name=="volume"?SyntheticNew[0]:name=="original"?SyntheticOrig[1]:SyntheticNew[3];
        var modified=File.ReadAllBytes(P(path)); modified[0]^=1;
        Write(path,modified);
        bool blocked=false;
        try {app.Run("restore");} catch(InvalidOperationException){blocked=true;}
        bool preserved=File.Exists(P(path)) && File.ReadAllBytes(P(path)).SequenceEqual(modified);
        bool saved=Directory.GetFiles(P(backup),Path.GetFileName(path),SearchOption.AllDirectories).Any(k=>File.ReadAllBytes(k).SequenceEqual(modified));
        Console.WriteLine(name+" "+phase+" blocked="+blocked+" preserved_in_place="+preserved+" saved_in_backup="+saved);
    }
    public static void Main(string[] args) {
        Console.OutputEncoding=new UTF8Encoding(false);
        int i=0;
        Action<string,string,bool> test=(name,stage,patched)=>{
            root=Path.Combine(args[0],(++i).ToString());
            Seed(name,Guid.NewGuid().ToString("N"),stage,19,patched,true,false);
        };
        test("index","installed",true);
        test("index","installing",false);
        test("index","restoring",false);
        test("original","restoring",false);
        test("volume","installed",true);
        test("partial","installed",true);
        test("revert","installed",false);
        var data=NativePayloadData.Parse(File.ReadAllBytes("payload.bin"));
        Console.WriteLine("donor entries="+data.DonorAssets.Count+" all_mode0="+data.DonorAssets.Count(d=>d.Fids.All(f=>f.Mode==0))+" mode0_refs="+data.DonorAssets.Sum(d=>d.Fids.Count(f=>f.Mode==0)));
    }
}
"""
    (tmp/'Probes.cs').write_text(src,encoding='utf8')
    result['probes']=run(tmp/'Probes.cs','Probes','extra')
    print('baseline',len(result['baseline']),*result['probes'],sep='\n')
    check(all('blocked=True preserved_in_place=True' in row for row in result['probes'][:5]))
    check('rejected' in result['probes'][5])
    check(all(sha((here/n).read_bytes())==fingerprint for n,fingerprint in result['sources'].items()))
    result['all_passed']=True
    if '--check' in __import__('sys').argv: raise SystemExit(0)
    import io
    readme=(here/'TESTING-5.6.0.md').read_text(encoding='utf8')
    buf=io.BytesIO()
    with zipfile.ZipFile(buf,'w',compression=zipfile.ZIP_DEFLATED) as zf:
        zf.writestr(name,new)
        zf.writestr('使用说明.txt',readme.encode('utf-8-sig'))
        zf.writestr('SHA256.txt',sha(new)+'  '+name)
    dest=out/'OctoCN-5.6.0-Experimental-Compat-x64.zip'
    with zipfile.ZipFile(io.BytesIO(buf.getvalue())) as zf:
        check(zf.testzip() is None and zf.read(name)==new)
    other=out/(lab.stem+'.zip')
    check(not (out/name).exists() and not dest.exists() and not other.exists())
    with other.open('xb') as f:f.write(lab_zip)
    check(other.read_bytes()==lab_zip)
    result.update(offline_zip=other.name,offline_zip_sha256=sha(other.read_bytes()))
    with dest.open('xb') as f:f.write(buf.getvalue())
    with (out/name).open('xb') as f:f.write(new)
    check((out/name).read_bytes()==new)
    result.update(zip=dest.name,zip_sha256=sha(dest.read_bytes()))
    print(dest)
finally:
    report.write_text(json.dumps(result,indent=2),encoding='utf8')
    check(tmp.parent==parent and tmp.resolve()==tmp and tmp.name=='octocn-code-'+token and (tmp/'.owner').read_text()==token)
    for p in tmp.rglob('*'):
        check(p.resolve()==p and not p.is_junction() and not p.is_symlink() and p.name!='.git' and (not p.is_file() or p.stat().st_nlink==1))
    shutil.rmtree(tmp)
    result['removed']=not tmp.exists()
    report.write_text(json.dumps(result,indent=2),encoding='utf8')
    print(report,result['removed'])
