"""Record package integrity, actual coverage and project preservation after cleanup."""
from lab_tools import *
import re
def get(p):return json.loads(p.read_bytes())
def save_review():
    d=get(out/'performance.json')
    v=d['5.6.2']; old=d['5.6.1']; comp=d['standalone']
    art=get(out/'dual-coverage.json')['art']
    iso=get(out/'isolation.json')
    preserve=get(out/'preservation.json')
    ledger=get(out/'rollback-ledger.json')
    suite=[get(p) for p in out.glob('run-*.json')]
    pack=next(x for x in suite if x['stage']=='release' and x['passed'])
    check(iso['cleaned'] and iso['verified_after'] and not Path(iso['work']).exists(),'temporary client')
    check(all(x['passed'] and x['cleaned'] and not Path(x['temp']).exists() for x in suite),'temp stages')
    check(ledger['sha256']==sha(out/ledger['zip']),'backup')
    before=get(out/'base.json')
    prev=Path(os.environ['PREV_SRC']); prevdir=Path(os.environ['PREV_RUN'])
    older=get(next(p for p in prevdir.glob('run-release-*.json') if get(p)['passed']))
    preserve['previous_sources']=len(before)
    preserve['previous_changed']=[k for k,h in before.items() if not (prev/k).is_file() or sha(prev/k)!=h]
    preserve['previous_zip_unchanged']=sha(prevdir/older['zip'])==older['zip_sha256']
    with zipfile.ZipFile(out/pack['zip']) as z:
        check(z.testzip() is None and len(z.namelist())==2,'player files')
        exe=next(p for p in z.namelist() if p.endswith('.exe'))
        check(hashlib.sha256(z.read(exe)).hexdigest()==pack['exe_sha256'] and z.read('使用说明-5.6.2.txt')==(src/'使用说明-5.6.2.txt').read_bytes(),'player bytes')
    preserve['all_cleaned']=len(suite)
    write(out/'protection-final.json',preserve)
    check(all(not preserve[k] for k in ('changed','r3_changes','prev_changed','previous_changed')) and preserve['settings'] and preserve['previous_zip_unchanged'],'inventory difference')
    print(preserve)
    def fmt(n):return str(int(n//60))+' 分 '+format(n%60,'04.1f')+' 秒' if n>=60 else format(n,'.1f')+' 秒'
    labels=[('fallback_install','原生失败后自动安装兼容汉化，不带可选贴图'),('core_references','无可选贴图时的地图和模型核验'),('art_references','带可选贴图时的地图和模型核验'),('dual_upgrade','带贴图双分支升级，包含上行核验'),('exercise','多次安装、中断、复查、还原全流程')]
    table='\n'.join('| '+name+' | '+fmt(old[k])+' | '+fmt(v[k])+' | '+('缩短 ' if d['percent_less'][k]>=0 else '增加 ')+str(abs(d['percent_less'][k]))+'% |' for k,name in labels)
    main=Path(v['path']).read_text('utf-8-sig')
    check('missing-nonvoice=1 missing-voice=0' in main and 'missing-nonvoice=0 missing-voice=100530' in main and 'example=8850025' in main,'document baseline gaps')
    en,zh=art['tables']['enUS'],art['tables']['zhCN']
    check(art['size']==[13475,14013,13475] and art['full_art'] and art['scripts_equal']==45,'coverage')
    text=f"""# OctoCN 5.6.2 安装耗时与下载残留复核

适用范围为 Forever 1.60.1.70938，Windows x64。仅供隔离测试。安装前退出游戏和 Launcher，安装期间保持关闭，无需进入游戏。保留 5.5.13 R3 作为稳定版。

## 安装行为

- 旧的已知下载标记在游戏根目录和 Data/data 中静置满 15 秒，可只读锁定且关联文件未被写入时，允许继续。不删除、不移动、不清空玩家下载。
- 最近变化的下载、仍有写入的文件、安装中出现的新下载、无法核实的路径与文件归属仍会暂停写入。关闭更新并等写入停止满 15 秒后可重试。将来时间戳需要核对系统时钟。
- 首次原生失败且已确认英文原版完整、无未完成事务时，自动回到兼容安装一次。只复用本次摘要，重新打开每个文件核对 NTFS 身份与变更记录。记录缺失或变化时重新读取。
- 最终版的独立兼容与双分支两个测试场景均放入 forever.torrent.aria2 和 Data/data/update.part。安装与还原结束后核对内容摘要和最后写入时间，全部保持原样。实验脚本最后只移除自己的标记。

## 计时结果

使用隔离副本和控制台驱动。两版均有可用分卷缓存。各阶段存在包含关系，不能相加。设备负载不同，单次结果仅供估算。

| 同一操作 | 5.6.1 | 5.6.2 | 用时变化 |
| --- | ---: | ---: | ---: |
{table}

- 单独进行的默认兼容安装带全贴图，用时 {fmt(comp['install'])}。连同安装后额外回读和还原共 {fmt(comp['including_review_and_restore'])}。
- 诊断轮没有预热。首次原版分卷核对阶段耗时 {fmt(d['diagnostic_before_handoff']['original_pin_phase'])}。修复前原生失败后的重复核对阶段耗时 {fmt(d['diagnostic_before_handoff']['fallback_pin_phase'])}。单测排除磁盘缓存后得到 `{d['no_disk_memo']}`，只计时分卷身份复用。完整回退阶段从开始核对分卷至合并数据表用了 {fmt(v['fallback_pin_phase'])}，包括分支检查。新安装仍可能完整读取约 72.8 GB。
- 双分支升级从确认回滚成功起算，至安装器报告完成为止。之后测试器另做独立检查 {fmt(v['postcheck'])}，再还原并核对原版 {fmt(v['restore_tail'])}。两者未计入升级耗时。
- 数据表与界面脚本每条分支合并一次。地图模型按物理地址读取并校验。构建与整份引用清单完全一致才复用已验证的长度与类型，差异触发完整解码。只在文件持续锁定、位置和摘要一致时复用本次读取结果。独立复查仍重新读文件。

## 整体提速受限的环节

带贴图升级的 5.6.2 实测总耗时比 5.6.1 少 7.3 秒。按日志同一事件拆分后，地图与模型节省了 224.5 秒，其他步骤合计多用 217.2 秒。两次测试分时运行，无法只根据单次墙钟时间判定具体代码的性能变化。

| 双分支升级阶段 | 5.6.1 秒 | 5.6.2 秒 |
| --- | ---: | ---: |
| 开始重试到核验地图之前 | 232.6 | 270.6 |
| 地图与模型 | 309.6 | 85.1 |
| 构建索引、写入与生成配置 | 45.2 | 78.3 |
| 逐项核验暂存资源 | 118.8 | 141.8 |
| 切回原版、核对归属与提交索引 | 54.5 | 173.6 |
| 已提交资源的回读 | 143.5 | 147.5 |

独立还原时，进度 55 到 95 的构建回读、索引保护和归属核对，5.6.1 用时 26.4 秒，5.6.2 用时 198.3 秒。同版本早期诊断轮完整还原阶段用了 70.6 秒。现有日志不能继续拆分成单个函数的耗时。保留了这些保护，避免中断或外部修改后错误删除资源。整体用时尚未稳定改善。

## 验收

- 打包版 29 个核心源码文件、词库规则及快速校验数据与最终安装试验一致。用非 TEST 控制台入口通过 59 项检查。窗口入口只编译、拆包核对，未运行。
- 81 项异常用例，恢复、语言、跨阶段、贴图、增量和 R3 六组回归通过。模拟中断提交后 21 个兼容安装文件完全一致。R3 升级中断后用 R3 独立复查并通过，恢复原版成功。
- 100,387 和 90,430 条引用分别命中已验证的清单。替换摘要、长度、位置或解除锁定均拒绝复用。另取 320 张真实贴图完整解码，逐项一致。
- 有可选贴图时独立兼容安装及双分支中的 enUS 各 13,475 条，zhCN 为 14,013 条。两边沿用 5.6.1 补齐的 3,259 项包括 3,040 项世界地图、1 个图标和 218 项未分类贴图。5.6.1 原有中文资源覆盖未减少。45 份生成的界面脚本与安装内容逐项一致。
- 语言表头检查覆盖 enUS {en['statuses']['localized']} 张和 zhCN {zh['statuses']['localized']} 张，反向语言均拒绝。两边还有 {en['statuses']['unreadable']} 和 {zh['statuses']['unreadable']} 个未解析项目。8 张特殊封装只核对已知数据，内部语义待验。
- 英文分支有一个沿用的非语音本地缺口 8850025。中文分支选中路径非语音本地缺口为零，中文语音本地未命中 100,530 条，设置请求英文语音。仅为离线索引结果。
- 4 种分辨率、8 种语言、9 档字号和插件开关组合共 576 项模拟通过，界面缩放固定为 1。另有 192 项语言模拟。未进入游戏，未运行 Launcher 或图形化安装器。GetLocale() 是否持续为 zhCN、#121、语音、贴图渲染、像素与界面交互均待实机验证。

## 文件与清理

- 保护清单核对真实客户端 {preserve['live_files']} 项及账号记录摘要、R3 的 {preserve['r3']} 项、5.6.0 包、5.6.1 的 {len(before)} 个源文件和压缩包，未发现变化。
- 还原后的 {iso['original_count']} 个输入文件重新计算 SHA-256，全部与副本初始匹配。已清理本次主副本 `{iso['work']}` 和 {len(suite)} 个临时测试目录。各路径保存在 isolation.json 和 run-*.json。保留日志、清单、复查数据及 {ledger['count']} 个回滚文件的核验归档，供追溯。
- [实验包]({pack['zip']}) 的 SHA-256 为 `{pack['zip_sha256']}`。
- [分阶段计时](performance.json) · [双分支资源](dual-coverage.json) · [逐项地图核对](verified-art.csv) · [保护清单](protection-final.json) · [清理记录](isolation.json)
"""
    (out/'5.6.2-安装耗时与残留验收.md').write_text(text,'utf8')
if __name__=='__main__':save_review()
