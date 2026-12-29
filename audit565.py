"""Check per-run isolation and correlate full release results. Run before and after lab_finish.tidy()."""
from lab_tools import *
from lab_evidence import rows
from lab_measure import clockdata
import re
read=lambda p:json.loads(p.read_bytes())
def audit(final):
    iso=read(out/'isolation.json')
    old=Path(os.environ['OLD564'])
    baseline=read(out/'baseline.json')
    preserved={}
    for name,folder in [('R3',Path(os.environ['OCTOCN_R3'])/'dist/5.5.13-R3'),('562',src.parent/'OctoCN-5.6.2'),('563',src.parent/'OctoCN-5.6.3'),('564',src.parent/'OctoCN-5.6.4')]:
        prev=baseline[name]
        check(len(prev)>0 and all((folder/k).is_file() and sha(folder/k)==v for k,v in prev.items()),'prior '+name)
        preserved[name]=len(prev)
    for label in ('OLD562','OLD563','OLD564'):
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
    expected={'regression','release','entry565','windows-link','install','speed','handoff','maps','141','141-51','p0','reuse562','reuse563','reuse564','identity','official-flow','migration','donor','faults','upgrade','contract'}
    check(expected<=phases.keys(),str(expected-phases.keys()))
    latest=lambda k:phases[k][-1]
    release=latest('release')
    check(sha(out/release['zip'])==release['zip_sha256'],'release hash')
    check(release['contracts']=='PASS 43' and latest('entry565')['test'][-1]=='TOTAL 15','contract/entry')
    for k in ('entry565','windows-link','p0','maps','speed','handoff','141','141-51','reuse562','reuse563','reuse564','faults','regression'):
        check(latest(k)['code']==release['code'],k+' version')
    check(latest('upgrade')['current']['code']==release['code'],'upgrade source')
    check(latest('windows-link')['gui_executions']==0 and all(not Path(p).exists() for p in latest('windows-link')['links']),'test link')
    check(latest('faults')['cases'][-1]=='PASS 81' and len(latest('regression')['suites'])==6,'regression')
    import csv,itertools
    ui=latest("p0")
    test=list(csv.DictReader((out/ui["matrix_file"]).read_text("utf-8-sig").splitlines()))
    axes=set(itertools.product('zhCN zhTW enUS deDE frFR esES ruRU koKR'.split(),
        ['1366x768','1920x1080','2560x1440','3440x1440'],[format(i/10,'.1f') for i in range(7,16)],['false','true']))
    check(len(test)==576 and axes=={(r["locale"],r["width"]+"x"+r["height"],r["fontMultiplier"],r["plugin"]) for r in test} and
          all(r["uiScale"]=="1.0" and r["layout"]=="untouched" and all(r[k]=="ok" for k in ["quest","combat","protected","tooltip"]) for r in test),"UI axes")
    check(sha(src/"app.manifest")==release["manifest"] and sha(src/"AliasSizes.gz")==release["alias_sizes"],"manifest/size hints")
    proof=next(q for q in phases["dictionary"] if q["test"]==sha(src/"Dictionary565.lua"))
    check(proof["code"]==release["code"] and proof["totals"]==[15857,13077334,113701,113671,0,30,0,30],"dictionary parity")
    check(latest('spare-site')['code']==release['code'] and len(latest('spare-site')['passed_cases'])==16,'alternate sites')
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
        check(len(actions)=={'fresh':6,'exercise':12,'compat':6}[run],'simulation count')
        launches[run]=actions
        for result in actions:
            stage={'ok':'official','resident':'official-running'}.get(result['case'],'manual')
            check(result['stage']==result['sequence']==stage and result['pid']==('565' if stage=='official' else '0')
                and result['hashed']=='0' and result['reused']=='0' and 'config' not in result,'official only')
    oldperf=read(old/'performance.json')
    check(len(read(out/'static-audit.json')['checks'])>=29 and release['gui_runs']==0,'static')
    phase=latest('official-flow')
    check(all(phase['checked'].values()) and not phase['launched'],'official flow')
    check(latest('identity')['removedCR']==21 and latest('identity')['beforeSplitBytes']==19514674,'original code')
    migration=latest('migration')
    check(migration['restored'] and sha(out/migration['log'])==migration['log_hash'] and all(migration[v]['matchesFresh'] for v in ('564','565')),'migration')
    check(migration['565']['code']==release['code'] and migration['565']['stub']==latest('entry565')['stub_sha256'],'migration target')
    check(migration['564']['code']==latest('identity')['564']['code'] and migration['564']['stub']!=migration['565']['stub'],'migration source')
    check(all(sha(src/k)==v for k,v in release['code'].items()),'shipped code')
    check(len(phases['install'])==3 and all(i['code']==release['code'] for i in phases['install']),'all installations')
    check(set(next(q for q in phases['aura'] if 'modified' in q)['modified'])=={'Blizzard_SharedXMLGame/Tooltip/TooltipDataHandler.lua'} and not next(q for q in phases['aura'] if 'modified' in q)['no_exact_match'],'dependency sites')
    before=old/(Path(oldperf['fresh']['log']).stem+'-1-zhCN.txt')
    after=out/(Path(perf['fresh']['log']).stem+'-1-zhCN.txt')
    diffs={}
    for label,prefix in [('zhCN',''),('enUS','EN|')]:
        a=rows(before,prefix); b=rows(after,prefix)
        diffs[label]=dict(count=len(b),missing=len(a.keys()-b.keys()),extra=len(b.keys()-a.keys()),changed=sum(a[k]!=b[k] for k in a.keys()&b.keys()))
        changed={k for k in a if b.get(k)!=a[k]}
        check(changed=={'5612756','5613055'} and not a.keys()-b.keys() and b.keys()-a.keys()=={'5612373','5613209','5613856','5614103'},'unreviewed changes '+label)
        diffs[label].update(changed_ids=sorted(changed),added_ids=sorted(b.keys()-a.keys()))
        for target in ('141','141-51'):
            probe=latest(target)
            check(probe['ref_same_no_bom_normalized'] and len(probe['results'])==14 and all(b[p[6:-4]][1]==h for p,h in probe['files'].items()) and probe['sizes']['translated'][2]==b['5613055'][1],'host mismatch')
    check(coverage['art']['full_art'] and coverage['art']['aliases']==90430 and coverage['art']['scripts_equal']==49,'resource checks')
    record=dict(preserved=preserved,accepted={k:len(v) for k,v in phases.items()},non_passing_diagnostic_runs=rejected,
          receipts=receipts,scratch_cleared=len(receipts),previous_resource_comparison=diffs,launches=launches,
          migration=migration["log"],probe_count=28,
          real_GetLocale=None,real_game_or_launcher_runs=0,desktop_files_created_outside_test=0,
          primary_fixture=iso['work'],fixture_removed=iso['cleaned'],restore_hashes_verified=iso.get('verified_after',False))
    if final:
        ledger=read(out/'rollback-ledger.json')
        check(iso['cleaned'] and iso['verified_after'] and not Path(iso['work']).exists() and sha(out/ledger['zip'])==ledger['sha256'],'cleanup and rollback')
        record['backup_files']=ledger['count']
    write(out/('protection-final.json' if final else 'before-cleanup.json'),record)
    print('receipt count',len(receipts),'old assets',diffs,'cleanup',iso['cleaned'])
if __name__=='__main__':audit('--final' in sys.argv)
