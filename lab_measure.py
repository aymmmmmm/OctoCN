"""Compare installation stages without counting test-only startup simulations."""
from lab_tools import *
from lab_evidence import rows, analyze
import re
get=lambda p:json.loads(p.read_bytes())
def clockdata(p):
    return [(float(x),phase,text) for x,phase,text in re.findall(r'^(\d+\.\d+)s (\S+) (.*)$',p.read_text('utf-8-sig'),re.M)]
def measure():
    receipts=[get(p) for p in out.glob('run-*.json') if get(p)['passed']]
    release=next(d for d in receipts if d['stage']=='release')
    check(all(sha(src/k)==v for k,v in release['code'].items()) and sha(src/'AliasSizes.gz')==release['alias_sizes'],'released sources')
    check(sha(out/release['zip'])==release['zip_sha256'] and release['gui_runs']==0,'release')
    trials=[d for d in receipts if d['stage']=='install' and d['code']==release['code']]
    exercise=next(d for d in trials if d.get('exercise'))
    single=next(d for d in trials if d.get('compat_art') and d['modes']==['enUS'])
    fresh=next(d for d in trials if d['modes']==['zhCN'])
    report={}
    for name,q in [('exercise',exercise),('fresh',fresh),('compat',single)]:
        check(q['cleaned'] and q['marker_cleanup'] and q['retained_markers']==2,'residues')
        check(q['rule_hash']==release['rule_hash'] and q['alias_sizes']==release['alias_sizes'] and q['play_audit']==sha(src/'LabPlay.cs') and q['branch_audit']==sha(src/'LabBranch.cs'),'same core')
        log=out/q['log']
        data=clockdata(log)
        def at(phase,tag,n=-1):return [t for t,s,m in data if s==phase and m.startswith(tag)][n]
        def delta(a,b):return round(b-a,1)
        results=report[name]={'log':log.name,'sha256':sha(log),'wall_time':at('restore','exact baseline')}
        results['mock_seconds']=0
        for i,lang in enumerate(q['modes'],1):
            key=str(i)+'-'+lang
            tests=[m for t,s,m in data if s==key and m.startswith('mock launch ') and '[' in m]
            result=results[lang]={'simulated':tests,'mock_seconds':delta(at(key,'mock launch begin'),at(key,'mock launch end'))}
            results['mock_seconds']+=result['mock_seconds']
            check(len(tests)==(10 if lang=='zhCN' else 1),'simulations')
            result['install']=delta(at(key,'verified prior enUS after failure') if lang=='zhCN' and name=='exercise' else at(key,'initial'),at(key,'100 '))
            result['pin']=delta(at(key,'34 '),at(key,'39 '))
            if lang=='zhCN':
                result['art_references']=delta(at(key,'49 '),at(key,'52 '))
                result['stage_review']=delta(at(key,'83 '),at(key,'86 '))
                result['switch']=delta(at(key,'86 '),at(key,'93 '))
                result['readback']=delta(at(key,'93 '),at(key,'100 '))
                check(all(any(s==key and m.startswith(tok) for t,s,m in data) for tok in ('verified 14013 entries','verified enUS fallback=13475','alias verified=90430 decoded=0 pinned=180860')),'full resource validation')
            if name=='exercise' and lang=='enUS':
                result['first_pin']=delta(at(key,'34 ',0),at(key,'39 ',0))
                result['auto_fallback']=delta(at(key,'1 '),at(key,'verified automatic compatibility'))
                check('复用 103 次' in log.read_text('utf-8-sig'),'volume reuse')
            if name=='exercise' and lang=='zhCN':
                result['core_references']=delta(at(key,'49 ',0),at(key,'52 ',0))
                at(key,'candidate verified=100387 decoded=0 pinned=100387')
        results['restore']=delta(at('restore','8 '),at('restore','exact baseline'))
        results['without_simulations']=round(results['wall_time']-results['mock_seconds'],1)
    check('automatic dual install' in (out/fresh['log']).read_text('utf-8-sig'),'automatic fresh route')
    h=Path(exercise['log']).stem
    f=Path(fresh['log']).stem
    e=Path(single['log']).stem
    analyze(h,e)
    p=out/(h+'-2-zhCN.txt'); z=out/(f+'-1-zhCN.txt')
    check(rows(p)==rows(z) and rows(p,'EN|')==rows(z,'EN|')==rows(out/(e+'-1-enUS.txt')),'identical fresh and upgraded maps')
    check((out/(f+'-1-zhCN-profile.txt')).read_bytes()==(out/(h+'-2-zhCN-profile.txt')).read_bytes(),'fresh profile')
    previous=get(Path(os.environ['OLD562'])/'performance.json')
    report['5.6.2']=previous['5.6.2']
    report['5.6.2_compat']=previous['standalone']
    report['matched_receipts']=[p.name for p in sorted(out.glob('run-*.json')) if get(p)['passed'] and get(p).get('code',get(p).get('current',{}).get('code'))==release['code']]
    write(out/'performance.json',report)
    print([(k,v['wall_time']) for k,v in report.items() if isinstance(v,dict) and 'wall_time' in v])
if __name__=='__main__':measure()
