"""Document retained IDs. Publish no player names, chat messages or cache payloads."""
from lab_tools import *
from lab_replay import replay
import csv,collections

def classify(review):
    check(review.parent==out and review.is_dir() and plain(review),'review output')
    with stage("gap-list") as (tmp,d):
        samples=[]
        replay(Path(os.environ['OCTOCN_DATA']),fixture().parent/'samples',tmp,samples)
        def ids(lang):
            with (review/lang/'review.csv').open(encoding='utf-8-sig') as f:
                return {(r['kind'],int(r['id'])) for r in csv.DictReader(f)}
        missing=ids('enUS')
        check(missing==ids('zhCN'),'branch IDs differ')
        rows=[]
        for k,i,s in samples:
            if (k,i) not in missing:continue
            if k=='item' and s.startswith('Monster -'):tag='怪物装备或内部道具命名'
            elif k=='object' and '.mdx' in s.lower():tag='模型路径'
            elif '(DNT)' in s:tag='原文标明 DNT'
            elif s=='ggggfg' or s.startswith('TEST '):tag='疑似占位或测试文本'
            elif s=='lowerLdoor':tag='门组件内部标识'
            else:tag='名称或用途待人工确认'
            rows.append([k,i,tag])
        check(len(rows)==len(missing),'sample uniqueness')
        dest=review/'retained-ids.csv'
        with dest.open('x',encoding='utf-8-sig',newline='') as f:
            w=csv.writer(f);w.writerow(['类别','ID','保留原文原因']);w.writerows(sorted(rows))
        d.update(file=dest.relative_to(out).as_posix(),count=len(rows),groups=collections.Counter(t for k,i,t in rows),sha256=sha(dest))
        print(d['groups'],len(rows))
if __name__=='__main__':classify((out/sys.argv[1]).resolve())
