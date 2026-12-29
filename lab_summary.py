"""Final integrity record and human-readable report. All records point to this task only."""
from lab_tools import *
get=lambda p:json.loads(p.read_bytes())
def run_report():
    iso=get(out/'isolation.json')
    status=get(out/'preservation.json')
    ledger=get(out/'rollback-ledger.json')
    oldsrc=Path(os.environ['SRC562'])
    previous=Path(os.environ['OLD562'])
    base=get(out/'base.json')
    older=next(get(p) for p in previous.glob('run-release-*.json') if get(p)['passed'])
    status['old562_files']=len(base)
    status['old562_changed']=[f for f,h in base.items() if not (oldsrc/f).is_file() or sha(oldsrc/f)!=h]
    status['old562_zip']=sha(previous/older['zip'])==older['zip_sha256']
    phases=[get(p) for p in out.glob('run-*.json')]
    check(iso['verified_after'] and iso['cleaned'] and not Path(iso['work']).exists(),'copy cleanup')
    check(all(p['cleaned'] and not Path(p['temp']).exists() for p in phases),'scratch cleanup')
    check(ledger['sha256']==sha(out/ledger['zip']),'backups')
    status['stages_cleaned']=len(phases)
    write(out/'protection-final.json',status)
    check(not any(status[k] for k in ['changed','r3_changes','prev_changed','old562_changed']) and status['settings'] and status['old562_zip'],'protection change')
    audit=get(out/'static-audit.json')
    perf=get(out/'performance.json')
    cov=get(out/'dual-coverage.json')
    package=next(x for x in phases if x['stage']=='release' and x['passed'])
    check(sha(out/package['zip'])==package['zip_sha256'],'archive')
    successful={q['stage']:q for q in phases if q['passed'] and q.get('code',q.get('current',{}).get('code'))==package['code']}
    check(all(k in successful for k in ['regression','upgrade','speed','maps','faults','release','handoff','reuse562','p0','install']),'tests')
    check(len(successful['regression']['suites'])==6 and successful['maps']['equal']==13181,'regressions')
    old=perf['5.6.2']
    combined=perf['exercise'];up=combined['zhCN'];fallback=combined['enUS']
    fresh=perf['fresh'];compat=perf['compat']
    actual=fresh['zhCN']
    art=cov['art']
    check(art['size']==[13475,14013,13475] and art['scripts_equal']==45 and art['full_art'],'art')
    en=art['tables']['enUS'];zh=art['tables']['zhCN']
    def show(sec):
        return str(int(sec//60))+' 分 '+format(sec%60,'04.1f')+' 秒' if sec>=60 else format(sec,'.1f')+' 秒'
    metrics=[('自动回退至兼容安装，不带外部贴图',old['fallback_install'],fallback['auto_fallback']),
             ('基础资源的地图和模型核对',old['core_references'],up['core_references']),
             ('带贴图的地图和模型核对',old['art_references'],up['art_references']),
             ('带贴图的双分支升级',old['dual_upgrade'],up['install']),
             ('升级验证后的还原',old['restore_tail'],combined['restore']),
             ('单独兼容全贴图安装，对照组',perf['5.6.2_compat']['install'],compat['enUS']['install'])]
    table='\n'.join('| '+task+' | '+show(a)+' | '+show(b)+' | '+('缩短 ' if a>=b else '增加 ')+format(abs(a-b)*100/a,'.1f')+'% |' for task,a,b in metrics)
    launches=sum(len(s[lang]['simulated']) for s in (combined,fresh,compat) for lang in ('enUS','zhCN') if lang in s)
    checks=successful['p0']
    main=(out/combined['log']).read_text('utf-8-sig')
    check('missing-nonvoice=1 missing-voice=0' in main and 'missing-nonvoice=0 missing-voice=100530' in main and 'example=8850025' in main,'unresolved gaps')
    text=f"""# OctoCN 5.6.3 自动简中实验版验收

适用于 Forever 1.60.1.70938，Windows x64。安装前退出游戏和启动器。实验包只用于测试副本。官方入口可继续使用，5.5.13 R3 仍是稳定版。

## 安装和启动分开

- 玩家核对目录后直接点击“安装中文”。取消分支选择与首次安装时的贴图库询问。能匹配本地战网来源就补齐贴图，来源不可用时用内置核心资源。保留更换来源、字体及插件偏好。
- 默认构建双分支。首次原生候选失败，确认没有待恢复步骤并且仍为同一干净英文基底后，自动尝试兼容安装一次。升级被打断时先恢复此前可用版本。既有贴图会丢失时保留当前安装。
- 只有玩家点击“启动中文”或调用快捷方式才进入启动流程。安装、检查、修复、还原均不应启动游戏。快捷方式依赖原安装器路径，移动安装器后可直接重新打开程序。系统不允许创建快捷方式时，也保留程序按钮。
- 直接入口仅适用于已核实的 prod20 程序与完整双分支。验证组件通过后准备 `_forever_/WTF/OctoCN_Community563/zhCN.wtf`，使用独立配置请求启动。优先保留专用配置里的个人选项，默认配置、5.4 配置和账号数据不改。保留英文语音。
- 仅有兼容资源、组件不匹配、验证失败或配置异常时，尝试转到已核实的官方启动器，玩家仍需点击 Play。无法核实官方程序时提供手动入口说明。已发出游戏启动请求后不会自动再开第二个客户端。启动后的语言变化和进程崩溃无法通过安装阶段检测。
- 已知下载残留在最后写入至少 15 秒后、可只读锁定且关联文件没有写入者时放行。仍在下载、文件冲突、切换未完成及游戏占用会暂停写入。不要手动删除索引、账号档案或下载记录。
- “检查更新”检查本地安装与官方数据变化，不包含在线自更新。

## 时间

全新双分支安装（已复用 103 次分卷校验及 156 项资源缓存、没有活动汉化、带可选贴图）实测 **{show(actual['install'])}**。完整重跑时，已有分卷缓存的首次核对为 {show(fallback['first_pin'])}。无缓存的首轮诊断核对耗时 302.2 秒。不同轮次受缓存、负载和磁盘影响，上述两个值不相加。未测玩家机器的游戏启动时间。

| 同一阶段 | 5.6.2 | 5.6.3 | 本次变化 |
| --- | ---: | ---: | ---: |
{table}

本轮升级另复用了 156 项资源缓存，之前的 5.6.2 升级日志记录资源复用为零。测试负载也有变化，无法把差值全部归因于代码。升级按验证旧版回滚结束到新版本安装完成计。模拟启动、安装后额外审计与最终还原不计入安装时间。首次故障回退从进入兼容安装计。各子阶段不能相加。首次冷读和回退阶段对原版的核对分别为 {show(fallback['first_pin'])}、{show(fallback['pin'])}。独立测试排除了持久缓存，结果为 `{successful['handoff']['result'].strip()}`，仅计文件身份和分卷摘要复用。

已将原版的完整核对集中到实际合并阶段。还原移除覆盖前只在所有原始输入和当前元数据仍由同一批只读句柄锁定、重新核对内容一致的情况下复用分支读取结果。独立还原回读和索引保护均保留。

## 无界面证据

- 复制 {iso['original_count']} 个原始文件，共 {iso['total']:,} 字节。未复制可运行游戏、用户 WTF 或插件目录。实际游戏文件位置只用七字节占位标记。
- 3 个通过的物理安装流程各放置 2 个静置下载标记，内容、时间戳均保持不变。异常注入覆盖首次原生失败、损坏的历史对照、提交第 4 个索引后中断。21 个升级前兼容文件逐个复查通过。正式代码与测试驱动的核心文件、规则和地图校验提示一致。
- [非 TEST 控制台检查]({next(p.name for p in out.glob('run-release-*.json') if get(p)['passed'])}) 为 {package['contracts']}。另有 81 项异常检查、R3 升级中断恢复、六组回归和 320 张真实贴图重新解码。读取 5.6.2 已归档的真实双分支清单，完整配对可识别，单分支走升级，缺校验值的配对被拒绝。没有用真实玩家的已安装目录做升级试验。
- [发布包静态核对](static-audit.json) 扫描 {audit['il_methods']} 个带方法体的方法，完成 {len(audit['checks'])} 项核对。[调用指令](package-calls.json) 显示了验证、独立配置、启动的顺序。与 5.4 对比，基础资源包共 19,225,356 字节，逐字节相同。
- {launches} 次启动模拟。记录正常启动、再次启动、校验失败、旧版游戏、组件缺失、校验读写错误、并发占用、官方程序未知、已发起但结果未知、配置损坏和仅兼容安装。测试使用记录参数的替身，未运行实际程序，也未调用系统快捷方式组件。
- 新装与升级结果一致。zhCN 回读 14,013 项，enUS 回读 13,475 项。两条路径的兼容资源与单独兼容安装一致，中文引用 90,430 条。确认 3,259 项贴图映射，其中世界地图 3,040 项。英语分支原有非语音本地缺口 8850025 仍在，中文分支非语音本地缺口为零，中文语音记录有 100,530 条本地未命中。配置请求英文语音。
- 表头检查覆盖 enUS {en['statuses']['localized']} 张和 zhCN {zh['statuses']['localized']} 张，相反语言头被拒绝。另有 {en['statuses']['unreadable']} 和 {zh['statuses']['unreadable']} 个未解析项目。8 张特殊封装内部语义待验。
- 45 份界面脚本内容一致，{checks['negative_cases']} 组脚本反向检查。4 种分辨率、8 种语言、9 档字号、插件开关组合共 576 组状态模拟，界面缩放固定为 1。另有 192 组语言模拟。

## 测试脚本修正

首轮在安装与独立回读完成后，模拟器在读取事务之前创建了专用 WTF 文件夹。测试版的存档保护按设计拒绝继续，已还原原版。保留 [首轮诊断日志](txn-enUS-zhCN-0b94e570b351.log) 和失败记录。后续只修改测试驱动，模拟连接校验时才提供人工配置，每个用例结束后核对并移除。没有放宽隔离检查。上表取完整通过的重跑结果。清除主副本前复查了每次还原。

## 仍需实机确认

未打开任何图形窗口，未用 Computer Use，未执行真实安装器入口、启动器、连接组件或游戏。实际 Windows 快捷方式、点击响应、连接、登录、客户端是否读取独立配置、原始 GetLocale()、重启保持、#121、地图和字体渲染、语音及界面像素均待验。不能仅凭资源回读或模拟启动宣布原生中文已在游戏内生效。

## 保护与清理

- 真实客户端保护清单 {status['live_files']} 项、账号记录摘要、R3 的 {status['r3']} 项、5.6.0 包、5.6.2 的 {len(base)} 份文件及发行包均与原记录相符。
- 还原后 121 份原始输入重新计算摘要一致。已移除本次主副本 `{iso['work']}` 和 {len(phases)} 个独立测试目录，路径见 isolation.json 与 run-*.json。保留 {ledger['count']} 个回滚文件的核验归档、审计清单与日志，供复核。为减少游戏盘占用，回滚归档保存到 `{ledger["zip"]}`，摘要见 [回滚归档记录](rollback-ledger.json)。
- [实验包]({package['zip']}) 的 SHA-256 为 `{package['zip_sha256']}`。
- [分段用时](performance.json) · [双分支覆盖](dual-coverage.json) · [新装日志]({fresh['log']}) · [中断恢复与升级]({combined['log']}) · [保护记录](protection-final.json) · [副本清理](isolation.json)
"""
    (out/'5.6.3-无界面开发与验收.md').write_text(text,'utf8')
    print('receipt',status)
if __name__=='__main__':run_report()
