"""Code-only release review. Never load game files or launch the GUI."""
from pathlib import Path
import hashlib,json,os,shutil,subprocess,tempfile,uuid,zipfile,zlib
here=Path(__file__).resolve().parent
old=Path(os.environ.get('OCTOCN_INPUT',here/'private'))
out=here/'dist'
out.mkdir(exist_ok=True)
receipt=json.loads((here/'payload.lock.json').read_bytes())
meta=receipt['payload_meta']
def sha(b):return hashlib.sha256(b).hexdigest()
def check(ok):
    if not ok:raise RuntimeError('audit invariant failed')
sources=['CascEngine.cs','CascBuilders.cs','Install.cs','DynamicPatchers.cs','Window.cs']
sources+=['RestoreGuard.cs','Updates.cs','Resources.cs','Schema.cs','Difference.cs','Guard557.cs','Legacy54.cs','Fonts558.cs']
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
    import compile_spells
    pack,stats=compile_spells.compile_pack()
    check(stats['talent_nodes']==476 and not stats['talent_missing'])
    check(sha(compile_spells.gzip.decompress(pack))==stats['sha256'])
    (tmp/'Tooltip556.gz').write_bytes(pack)
    result['rules']=stats
    print(stats)
    (tmp/'payload.bin').write_bytes(raw)
    (tmp/'Map.cs').write_text('internal static class Map { public const long PayloadSize=%dL; public const string PayloadSha256="%s",CompatNamesSha256="%s"; }'%(len(payload),sha(payload),meta['compat_names_sha256']))
    csc=Path(os.environ['WINDIR'])/'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    (tmp/'Test.cs').write_text('internal class Test {public static bool SyntheticRecoveryMode=false,ForceBusy=false,LowSpace=false;public static string ReadOnlyBaseDataDir=null;}')
    def run(file,entry,sub,source_dir=here):
        target=tmp/(entry+'.exe')
        cmd=[csc,'/nologo','/codepage:65001','/optimize+','/platform:x64','/resource:'+str(tmp/'Tooltip556.gz')+',Tooltip556.gz','/define:TEST','/main:'+entry,'/out:'+str(target),'/r:System.IO.Compression.dll','/r:System.Windows.Forms.dll','/r:System.Drawing.dll',tmp/'Map.cs',tmp/'Test.cs',file]+[source_dir/n for n in sources if source_dir==here or n not in ("RestoreGuard.cs","Guard557.cs","Legacy54.cs","Fonts558.cs")]
        subprocess.run(cmd,cwd=tmp,check=True)
        path=tmp/sub/'cases'
        proc=subprocess.run([target,path],cwd=tmp,creationflags=subprocess.CREATE_NO_WINDOW,capture_output=True)
        if proc.returncode:print(proc.stdout.decode('utf8','replace')[-1700:]);print(proc.stderr.decode('utf8','replace')[:950])
        proc.check_returncode()
        return proc.stdout.decode('utf8').splitlines()
    name='OctoCN-5.5.12.2-Guard-x64.exe'
    stub=tmp/name
    subprocess.run([csc,'/nologo','/codepage:65001','/optimize+','/platform:x64','/resource:'+str(tmp/'Tooltip556.gz')+',Tooltip556.gz','/target:winexe','/out:'+str(stub),'/win32manifest:'+str(here/'app.manifest'),'/r:System.IO.Compression.dll','/r:System.Windows.Forms.dll','/r:System.Drawing.dll',tmp/'Map.cs']+[here/n for n in sources],cwd=tmp,check=True)
    new=stub.read_bytes()+payload
    for marker in ('otco-dev0',str(Path.home()),'TextureCases.cs'):
        for encoding in ('utf-8','utf-16le'):check(marker.encode(encoding).lower() not in new.lower())
    result.update(sources={n:sha((here/n).read_bytes()) for n in sources+['app.manifest','TextureCases.cs','Recovery.cs','Phases.cs','WindowCases.cs','build_offline.py','Tooltip556.lua','test556.lua','Display5512.lua','compile_spells.py']},exe_sha256=sha(new))
    (tmp/'fixture.pkg').write_bytes(new)
    result['window']=run(here/'WindowCases.cs','WindowCases','ui')
    print(result['window'],flush=True)
    for state in ('Legacy','Fresh'):
        name_png=state+'-'+token+'.png'
        shutil.copyfile(tmp/(state+'.png'),out/name_png)
    previous=tmp/'native553'
    previous.mkdir()
    baseline='8fdae49e7fce376de3d3913557c633c9d1b075c0'
    for src in sources:
        if src not in ('RestoreGuard.cs','Guard557.cs','Legacy54.cs','Fonts558.cs'):
            (previous/src).write_bytes(subprocess.check_output(['git','show',baseline+':'+src],cwd=here))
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
    check(result["tooltip"]=="tooltip cases passed 46")
    if '--fast' in __import__('sys').argv:raise SystemExit(0)
    result['textures']=run(here/'TextureCases.cs','TextureCases','images')
    print(result['textures'],flush=True)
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
    if '--check' in __import__('sys').argv: raise SystemExit(0)
    import io
    readme="""OctoCN 5.5.12.2 简体中文字体与插件兼容测试版（Windows x64）
沿用 5.5.11 Guard 索引保护，使用 enUS 加载中文。
首次安装、已还原或仅装提示的玩家可以直接安装，工具自动预检。只有历史备份时不用还原。
5.5.12 系列已安装且检查正常时不用重装。要更换字体或贴图设置，先还原再装。
若官方已换构建，先检查文件。若同一构建被恢复英文且仍有活动记录，先还原清理记录。
旧版活动记录或中断记录需先还原。灰色选项暂不可用。
字体模式仅用于此次安装。默认在缺失槽位优先复用本地 FRIZQT__ / ARIALN / MORPHEUS / SKURRI 中通过检查的中文 TrueType 字体。会在本地中文分卷保存副本，不上传，不覆盖外置文件。字体文件改动后须还原再装。可选智能补全、内置字体或完全不处理。外置字体缺字、插件私有字体与其他字体路径不能保证显示。
插件简中兼容可关闭。开启时只在游戏初始加载插件期间借用 AceLocale 的 GAME_LOCALE，登录时释放，不覆盖已有设置，不替换 GetLocale，不写插件、配置或存档。直接判断语言、过早或延后加载、缺少中文词库的插件仍可能是英文。部分任务与指南另有显示补译，跳过战斗和受保护窗口。更改选项需先还原再安装。
动态文本按原词、ID、格式和当前界面类型匹配，保留等级与进度。聊天仅处理已识别的链接及指定系统消息模板。改版或无法验证时保留原文。登录界面单独验证锚点。
提交前逐行核对原版索引、新增分卷和 KMT 保留区。检测到新一代索引时停止切换。
本包已做离线合成回归，尚未实机验收。建议先用独立副本。
1. 关闭游戏和 Octo 启动器。解压并运行本包 EXE，选择含 Data 和 _forever_ 的游戏根目录。
   发现客户端损坏或更新未完成时请先停止安装。此包供受控实机测试。
   本版按桶预留 KMT 更新区。贴图超额保留原图，核心放不下则停止，不升代。\n   本版逐卷检查 16 个分段头。存在未索引的分卷时不会跨号安装。还原仅隔离可证明归属的历史残卷，文件保留在备份目录。\n2. 如有 5.4 或 5.5.0 至 5.5.11（含 Guard）活动记录，先在本工具点「还原英文」。请勿叠装或删除备份。
   从 5.4 升级后若提示安装损坏，先用本版还原，再确认英文版能启动。若还原受阻或仍报错，停止叠装，保留备份并通过官方启动器校验。\n   5.4 仅按唯一可验证的备份恢复。旧配置、快捷方式与玩家自定义字体保留，不要使用旧启动入口。\n   旧版退出后即使已变回英文，也要先还原以清理旧记录。5.5.4 及更早版本无原分卷摘要，只核对核心资源。
   5.5.12.2 安装和同版本还原时会读取索引引用的全部原版分卷计算 SHA-256，耗时取决于硬盘速度。
   还原中发现文件损坏、缺失或新版本时保留记录。先完成官方校验，退出启动器后再重试。
3. 5.5.12.2 备份并更新当前 16 个同名索引及 .build.info，另建中文分卷，不升代，不改索引缓存。
   点「检查文件」再安装。默认只合入文字、界面和可用字体，保留原版贴图。
   可选战网贴图仅采用有英文原件依据、格式和长度校验通过的 BLP2。缺失及变动项保留原版。
4. 关闭工具，从官方 Octo 启动器点 Play。工具不会启动游戏或改写 Config.wtf。
5. 官方更新前请先还原英文。更新完成后重新检查并安装。已经更新时请用本工具检查，
   新构建和索引一致时可重装。检测到混合版本或下载残留时会停止，请完成官方更新及校验。
   若只恢复了原构建指针，请按提示先还原英文。不要手工复制上一阶段索引。
6. 若重装中断，首次还原只撤销未完成事务。保留旧记录时请按提示再检查。
   差异报告在 OctoCN-Community5512/backups/<本次编号>/changes.txt。
7. 标准提示框按编号和完整英文描述匹配天赋、技能和光环，保留实际数值。定制界面可能不经过该入口。\n8. 新增内容、改写的词条或无法可靠识别的表可能保留英文。第三方插件仍可能识别为 enUS。
9. 组件或 app.asar 摘要变化只表示文件改变，无法单凭摘要确定官方策略。找不到启动器时会标记未知。
   安装前预检并验证暂存数据，安装后再次回读。每次成功安装的环境记录见备份目录 environment.txt。
10. 同一构建的指针、索引被恢复或汉化文件消失时，按提示先还原英文清理记录。已成功还原的玩家无需重复还原。
   同构建多次失效后，仍可检查文件并手动确认本次重装。启动器可能再次下载原版文件。正常手动还原、重复检查、新构建不累计同一失效次数。
11. 字体明细分别显示内置映射及中文样本检测。外部同名字体优先保留，缺字时不会强行替换。
12. 天赋面板新增按标题和完整说明匹配的路径。自绘窗口、改写技能和未识别描述可能保持英文。
   若官方限制资源修改，可还原后选择「仅装提示」，只提供部分中文名称提示。
"""
    buf=io.BytesIO()
    with zipfile.ZipFile(buf,'w',compression=zipfile.ZIP_DEFLATED) as zf:
        zf.writestr(name,new)
        zf.writestr('使用说明.txt',readme.encode('utf-8-sig'))
        zf.writestr('SHA256.txt',sha(new)+'  '+name)
    dest=out/'OctoCN-5.5.12.2-x64.zip'
    with zipfile.ZipFile(io.BytesIO(buf.getvalue())) as zf:
        check(zf.testzip() is None and zf.read(name)==new)
    with dest.open('xb') as f:f.write(buf.getvalue())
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
