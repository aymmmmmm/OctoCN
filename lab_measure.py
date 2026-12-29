"""Compare equivalent headless log intervals, separately reporting the cold diagnostic run."""
from lab_tools import *
import re
def get(p):return json.loads(p.read_bytes())
def clockdata(p):
    return [(float(x),stage,text) for x,stage,text in re.findall(r'^(\d+\.\d+)s (\S+) (.*)$',p.read_text('utf-8-sig'),re.M)]
def timing(p):
    data=clockdata(p)
    def at(phase,tag,n=-1):
        return [t for t,step,line in data if step==phase and line.startswith(tag)][n]
    def delta(start,end):return round(end-start,1)
    a,b='1-enUS','2-zhCN'
    t={'path':str(p),'sha256':sha(p),
       'exercise':at('restore','exact baseline'),
       'original_pin_phase':delta(at(a,'34 ',0),at(a,'39 ',0)),
       'fallback_pin_phase':delta(at(a,'34 '),at(a,'39 ')),
       'fallback_install':delta(at(a,'1 '),at(a,'verified automatic compatibility')),
       'core_references':delta(at(b,'49 ',0),at(b,'52 ',0)),
       'art_references':delta(at(b,'49 '),at(b,'52 ')),
       'dual_upgrade':delta(at(b,'verified prior enUS after failure'),at(b,'100 ')),
       'postcheck':delta(at(b,'100 '),at(b,'verified 14013 entries')),
       'restore_tail':delta(at(b,'verified 14013 entries'),at('restore','exact baseline'))}
    return t
def measure():
    release=get(next(p for p in out.glob('run-release-*.json') if get(p)['passed']))
    check(sha(out/release['zip'])==release['zip_sha256'] and release['gui_runs']==0,'package')
    check(all(sha(src/k)==v for k,v in release['code'].items()) and sha(src/'AliasSizes.gz')==release['alias_sizes'],'published code')
    trials=[get(p) for p in out.glob('run-install-*.json') if get(p)['passed']]
    main=next(t for t in trials if t.get('exercise') and t['code']==release['code'])
    standalone=next(t for t in trials if t.get('compat_art') and t['code']==release['code'])
    for q in (main,standalone):
        check(q['rule_hash']==release['rule_hash'] and q['alias_sizes']==release['alias_sizes'] and q['driver']==sha(src/'LabInstall.cs'),'inputs')
        check(q['cleaned'] and q['retained_markers']==2 and q['marker_cleanup'],'markers')
    current=out/main['log']
    raw=current.read_text('utf-8-sig')
    for term in ('candidate verified=100387 decoded=0 pinned=100387','alias verified=90430 decoded=0 pinned=180860',
                 'verified enUS fallback=13475','verified 14013 entries','verified prior enUS after failure 21 files',
                 'verified automatic compatibility','exact baseline'):
        check(term in raw,term)
    past=Path(os.environ['PREV_RUN'])/'txn-enUS-zhCN-7e24200194ff.log'
    result={'5.6.1':timing(past),'5.6.2':timing(current)}
    result['percent_less']={k:round(100*(1-v/result['5.6.1'][k]),1) for k,v in result['5.6.2'].items() if isinstance(v,float)}
    result['diagnostic_before_handoff']=timing(out/'txn-enUS-zhCN-7bd97a739293.log')
    path=out/standalone['log']
    seq=clockdata(path)
    result['standalone']={'path':str(path),'sha256':sha(path),'install':round(next(t for t,st,line in seq if st=='1-enUS' and line.startswith('100 '))-seq[0][0],1),'including_review_and_restore':seq[-1][0]}
    result['no_disk_memo']=next(get(p)['result'].strip() for p in out.glob('run-handoff-*.json') if get(p)['passed'])
    result['matched_receipts']=[p.name for p in sorted(out.glob('run-*.json')) if get(p)['passed'] and get(p).get('code',get(p).get('current',{}).get('code'))==release['code']]
    write(out/'performance.json',result)
    print(json.dumps(result,ensure_ascii=False,indent=2))
if __name__=='__main__':measure()
