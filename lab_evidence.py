"""Correlate every resource tag with earlier evidence. Works from completed audit copies only."""
import csv,collections,re
from lab_tools import *
def read(p):return p.read_text('utf-8-sig')
def jsonfile(p):return json.loads(p.read_bytes())
def rows(p,prefix=''):
    result={}
    for line in read(p).splitlines():
        if not line.startswith(prefix+'RESOURCE|'):continue
        x=line[len(prefix):].split('|')
        # Compare identity, SHA-associated content/encoding keys and lengths.
        check(len(x)==8 and x[2] not in result,'duplicate resource '+x[2])
        result[x[2]]=(x[1],*x[3:7])
    return result
def kinds(d):return dict(collections.Counter(v[0] for v in d.values()))
def table(p):
    data=list(csv.DictReader(read(p).splitlines()))
    check(len({s['fid'] for s in data})==len(data),'DB2 duplicate')
    return data
def analyze(art,independent):
    past=out.parent/'OctoCN-5.6-locale-review-01a2b503'
    p2=Path(os.environ['OCTO_P2']); p4=Path(os.environ['P4'])
    folder=p4/jsonfile(p4/'results.json')['table_folder']
    original_en=rows(p2/'txn-enUS-e3dd13b354e1-1-enUS.txt')
    original_zh=rows(folder/'native-mounted.txt')
    no_art=rows(folder/'compat-mounted.txt')
    diff=list(csv.DictReader(read(past/'texture-review.csv').splitlines()))
    check(len(original_en)==13475 and len(original_zh)==10754 and len(no_art)==294 and len(diff)==3259,'previous records')
    result={}
    all_scripts=jsonfile(next(x for x in out.glob('run-p0*.json') if jsonfile(x)['passed']))['generated']
    check(len(all_scripts)==49,'UI count')
    for label,source in [('art',independent),('core',art)]:
        if not source:continue
        native=out/(art+('-2-zhCN' if label=='art' else '-staged-core')+'.txt')
        compat=out/((independent+'-1-enUS.txt') if label=='art' else (art+'-1-enUS.txt'))
        check('verified prior enUS after failure' in read(out/(art+'.log')),'rollback proof')
        check('exact baseline' in read(out/(source+'.log')),'restore')
        em=rows(native,'EN|');zm=rows(native);live=rows(compat)
        enbase=original_en if label=='art' else no_art
        zhbase=original_zh if label=='art' else {i:v for i,v in original_zh.items() if v[0] not in ('texture','model','caption','video')}
        d=result[label]=dict(english=kinds(em),chinese=kinds(zm),compat=kinds(live),size=[len(em),len(zm),len(live)])
        d['en_delta']=[k for k,v in enbase.items() if em.get(k)!=v]
        d['compat_delta']=[k for k,v in enbase.items() if live.get(k)!=v]
        d['zh_delta']=[k for k,v in zhbase.items() if zm.get(k)!=v]
        d['aliases']=next(int(x.split('|')[1]) for x in read(native).splitlines() if x.startswith('ALIAS|'))
        d['scripts_equal']=sum(all(k in t and t[k][1]==v for t in (em,zm,live)) for k,v in all_scripts.items())
        proof=next(jsonfile(p) for p in out.glob("run-identity-*.json") if jsonfile(p)["passed"])
        check(proof["removedCR"]==21 and proof["564"]["provider"]==proof["565"]["provider"],"login and provider proof")
        d["isolated_host"]=all(set(d[k])=={"5613055","5612756"} for k in ("en_delta","zh_delta","compat_delta"))
        check(d["isolated_host"],"unexpected change besides host and verified login CRLF")
        d["carriers"]=sorted(set(em)-set(enbase))
        check(d["carriers"]==sorted({"5613856","5612373","5614103","5613209"}) and set(live)-set(enbase)==set(d["carriers"]),"all four carriers")
        d['plans']={p.name:sha(p) for p in (native,compat)}
        d['mismatched_same_fid']=[i for i in em if em[i][0] in ('texture','font','lua') and em[i]!=zm.get(i)]
        if label=='art':
            matches=[]
            for x in diff:
                k=x['fid']
                ok=em.get(k)==zm.get(k)==original_en[k] and original_en[k][1:3]==(x['compat_ck'],x['compat_ek'])
                matches.append(dict(fid=k,category=x['category'],path=x['path_if_verified'],both=ok,ck=x['compat_ck'],ek=x['compat_ek']))
            d['textures_recovered']=dict(collections.Counter(x['category'] for x in matches if x['both']))
            d['extra_ids']=len(set(zm)-set(zhbase)-set(d['carriers']))
            with (out/'verified-art.csv').open('w',newline='',encoding='utf-8-sig') as f:
                w=csv.DictWriter(f,fieldnames=list(matches[0]));w.writeheader();w.writerows(matches)
            d['full_art']=all(x['both'] for x in matches) and d['extra_ids']==3259
            d['tables']={}
            for lang,marker in [('enUS','1'),('zhCN','16')]:
                current=table(native.with_name(native.stem+'-'+lang+'.csv'))
                gate=list(csv.DictReader(read(native.with_name(native.stem+'-'+lang+'-gate.csv')).splitlines()))
                district=next(x for x in current if x['fid']=='8208798')
                local=[x for x in current if x['status']=='localized']
                d['tables'][lang]=dict(total=len(current),statuses=dict(collections.Counter(x['status'] for x in current)),district=district,direct=sum(x['route']=='direct' for x in local),opposite_rejected=sum(x['opposite']=='reject' for x in local),gates=len(gate))
                check(all(t['status']!='foreign' for t in current) and len(local)>0 and all(t['opposite']=='reject' and t['locale']==marker for t in local),'foreign header')
                check(district['route'] in ('encoding-only','direct') and district['locale']==marker and len(gate)==14,'district')
    write(out/'dual-coverage.json',result)
    for label,d in result.items():
        print(label,{k:(len(v) if isinstance(v,list) else v) for k,v in d.items() if k!='tables'})
        check(d.get('full_art',True) and not d["mismatched_same_fid"],'resource mismatch')
        check(d['scripts_equal']==49 and d["isolated_host"],'locale/UI')
if __name__=='__main__':analyze(sys.argv[1] or None,sys.argv[2] or None)
