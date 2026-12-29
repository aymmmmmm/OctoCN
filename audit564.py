"""Check per-run isolation and correlate full release results. Run before and after lab_finish.tidy()."""
from lab_tools import *
from lab_evidence import rows
from lab_measure import clockdata
import re
read=lambda p:json.loads(p.read_bytes())
def audit(final):
    iso=read(out/'isolation.json')
    old=Path(os.environ['OLD563'])
    baseline=read(out/'baseline.json')
    preserved={}
    for name,folder in [('R3',Path(os.environ['OCTOCN_R3'])/'dist/5.5.13-R3'),('562',src.parent/'OctoCN-5.6.2'),('563',src.parent/'OctoCN-5.6.3')]:
        prev=baseline[name]
        check(len(prev)>0 and all((folder/k).is_file() and sha(folder/k)==v for k,v in prev.items()),'prior '+name)
        preserved[name]=len(prev)
    for label in ('OLD562','OLD563'):
        d=Path(os.environ[label])
        z=next(r for p in d.glob('run-release-*.json') if (r:=read(p))['passed'])
        check(sha(d/z['zip'])==z['zip_sha256'],'past binary')
        preserved[label]=z['zip_sha256']
    check(len(iso['originals'])==121 and iso['ready'],'copy')
    phases={}
    rejected={}
    receipts={}
    for file in sorted(out.glob('run-*.json')):
        phase=read(file)
        check(phase['cleaned'] and not Path(phase['temp']).exists(),'unfinished '+file.name)
        receipts[file.name]=sha(file)
        if not phase['passed']:
            rejected[file.name]=phase.get('error','initial diagnostic')[:160]
            continue
        phases.setdefault(phase['stage'],[]).append(phase)
    expected={'regression','release','entry564','windows-link','install','speed','handoff','maps','141','141-51','p0','reuse562','reuse563','donor','faults','upgrade','contract'}
    check(expected<=phases.keys(),str(expected-phases.keys()))
    latest=lambda k:phases[k][-1]
    release=latest('release')
    check(sha(out/release['zip'])==release['zip_sha256'],'release hash')
    check(release['contracts']=='PASS 66' and latest('entry564')['test'][-1]=='TOTAL 15','contract/entry')
    for k in ('entry564','windows-link','p0','maps','speed','handoff','141','141-51','reuse562','reuse563','faults','regression'):
        check(latest(k)['code']==release['code'],k+' version')
    check(latest('upgrade')['current']['code']==release['code'],'upgrade source')
    check(latest('windows-link')['gui_executions']==0 and all(not Path(p).exists() for p in latest('windows-link')['links']),'test link')
    check(latest('faults')['cases'][-1]=='PASS 81' and len(latest('regression')['suites'])==6,'regression')
    perf=read(out/'performance.json')
    coverage=read(out/'dual-coverage.json')
    launches={}
    for run in ('fresh','exercise','compat'):
        sample=out/perf[run]['log']
        check(sha(sample)==perf[run]['sha256'],'timing file')
        raw=clockdata(sample)
        actions=[]
        for time,phase,item in raw:
            if item.startswith('mock launch ') and '[' in item:
                actions.append({'case':item.split()[2],'sequence':item.split('[')[1].split(']')[0]})
            if item.startswith('launch status '):
                fields=dict(re.findall(r'(\w+)=([^\s]+)',item))
                check(fields['runtimeLocale']=='unverified','runtime claim')
                actions[-1].update(fields)
        check(len(actions)=={'fresh':13,'exercise':14,'compat':1}[run],'simulation count')
        launches[run]=actions
        for result in actions:
            check(result['sequence'].count('game')<=1,'second game')
            if result['case'] in ('ok','restart','resident'):
                check(result['stage']=='game' and result['config']=='present','missing flag')
            if result['case']=='restart':
                check(int(result['hashed'])==0 and int(result['reused'])>=103,'second run cache')
            if result['case']=='uncertain':check(result['sequence']=='verify,game','ambiguous spawn')
            if result['case']=='denied':check(result['sequence']=='verify,game,official','clear failure')
    oldperf=read(old/'performance.json')
    def timing(path):
        result={}
        last=None
        for t,s,m in clockdata(path):
            if m=='mock launch begin':last=t
            elif s.endswith('zhCN') and m.startswith('mock launch ') and '[' in m:
                result[m.split()[2]]=round(t-last,2);last=t
        return result
    times={key:timing(folder/record['fresh']['log']) for key,folder,record in [('563',old,oldperf),('564',out,perf)]}
    common=times['563'].keys()&times['564'].keys()
    check(len(common)==10,'common scenarios')
    stats={k:round(sum(data[i] for i in common),1) for k,data in times.items()}
    before=old/(Path(oldperf['fresh']['log']).stem+'-1-zhCN.txt')
    after=out/(Path(perf['fresh']['log']).stem+'-1-zhCN.txt')
    diffs={}
    for label,prefix in [('zhCN',''),('enUS','EN|')]:
        a=rows(before,prefix); b=rows(after,prefix)
        diffs[label]=dict(count=len(b),missing=len(a.keys()-b.keys()),extra=len(b.keys()-a.keys()),changed=sum(a[k]!=b[k] for k in a.keys()&b.keys()))
        check(a==b,'changed resource '+label)
        for target in ('141','141-51'):
            probe=latest(target)
            check(probe['ref_same_no_bom_normalized'] and len(probe['results'])==6 and probe['sizes']['translated'][2]==b['5613055'][1],'host mismatch')
    check(coverage['art']['full_art'] and coverage['art']['aliases']==90430 and coverage['art']['scripts_equal']==45,'resource checks')
    record=dict(preserved=preserved,accepted={k:len(v) for k,v in phases.items()},non_passing_diagnostic_runs=rejected,
          receipts=receipts,scratch_cleared=len(receipts),previous_resource_comparison=diffs,launches=launches,
          common_cases=sorted(common),test_elapsed_seconds=stats,scenario_seconds=times,
          real_GetLocale=None,real_game_or_launcher_runs=0,desktop_files_created_outside_test=0,
          primary_fixture=iso['work'],fixture_removed=iso['cleaned'],restore_hashes_verified=iso.get('verified_after',False))
    if final:
        ledger=read(out/'rollback-ledger.json')
        check(iso['cleaned'] and iso['verified_after'] and not Path(iso['work']).exists() and sha(out/ledger['zip'])==ledger['sha256'],'cleanup and rollback')
        record['backup_files']=ledger['count']
    write(out/('protection-final.json' if final else 'before-cleanup.json'),record)
    print('receipt count',len(receipts),'old assets',diffs,'common test time',stats,'cleanup',iso['cleaned'])
if __name__=='__main__':audit('--final' in sys.argv)
