from lab_tools import *
from lab_evidence import rows
from lab_measure import clockdata
get=lambda p:json.loads(p.read_bytes())
prior=Path(os.environ['OLD562'])
old=prior/'txn-enUS-zhCN-dc72e1658370-2-zhCN.txt'
fresh=out/'txn-zhCN-085128712519-1-zhCN.txt'
trial=out/'txn-enUS-zhCN-0b94e570b351.log'
meta=dict(previous=old.name,source_hash=sha(old),fresh=fresh.name,output_hash=sha(fresh),branches={})
for branch,prefix in [('zhCN',''),('enUS','EN|')]:
    one=rows(old,prefix);two=rows(fresh,prefix)
    delta=dict(previous=len(one),current=len(two),lost=len(one.keys()-two.keys()),extra=len(two.keys()-one.keys()),changed=sum(one[i]!=two[i] for i in one.keys()&two.keys()))
    meta['branches'][branch]=delta
    check(one==two,'old comparison')
def elapsed(log,start,finish):
    data=clockdata(log)
    return round(next(t for t,s,m in data if m.startswith(finish))-next(t for t,s,m in data if m.startswith(start)),1)
meta['initial_trial']={'file':trial.name,'hash':sha(trial),'fallback':elapsed(trial,'1 原生候选','verified automatic compatibility'),'launch_audit':'stopped by isolation check; log retained'}
write(out/'prior-resource-match.json',meta)
print(meta['branches'],meta['initial_trial']['fallback'])
report=out/'5.6.3-无界面开发与验收.md'
if report.exists():
    s=report.read_text('utf8')
    if 'prior-resource-match.json' not in s:
        s=s.replace('## 测试脚本修正','''## 与 5.6.2 的直接对照

[逐项核对结果](prior-resource-match.json) 覆盖上一版的 14,013 项中文和 13,475 项兼容资源，按文件 ID 对照类型、内容键、编码键及长度。缺失、新增、差异均为零。该检查覆盖包内资源，未覆盖游戏内渲染。

相同核心代码的首轮诊断中，自动兼容回退用时 163.8 秒，完整重跑为 223.7 秒，上一版记录为 207.5 秒。已消除回退时相同原版分卷的整套重复读取，整体回退并未稳定提速。首次诊断没有校验缓存，核对原版分卷阶段用了 302.2 秒。该时间只统计核对阶段，不是冷安装总耗时。

## 测试脚本修正''')
        report.write_text(s,'utf8')
    import re
    for link in re.findall(r'\]\(([^)]+)\)',s):check((out/link).exists(),link)
    print(report,report.stat().st_size)
