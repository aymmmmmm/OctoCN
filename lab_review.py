"""Offline comparison of clean English and Simplified Chinese merge outputs."""
from lab_tools import *
import csv,collections
import lab_fields,lab_replay

def audit():
    root=fixture()
    v5=Path(os.environ['OCTOCN_DATA'])
    with stage('review') as (tmp,m):
        suite=out/('review-'+tmp.name[-12:])
        suite.mkdir()
        exe=build(tmp,m,src/'LabMerge.cs')
        results={}
        for lang in ('enUS','zhCN'):
            runpath=tmp/lang;runpath.mkdir()
            (runpath/'.owner').write_text(tmp.name)
            shutil.copyfile(tmp/'payload.bin',runpath/'payload.bin')
            shutil.copyfile(tmp/'fixture.pkg',runpath/'fixture.pkg')
            dest=suite/lang;dest.mkdir()
            record=m[lang]={}
            record['output']=run(runpath,[exe,root,lang])
            shutil.copyfile(runpath/'tables.csv',dest/'tables.csv')
            rows=list(csv.DictReader((dest/'tables.csv').open(encoding='utf-8-sig')))
            record['headers']=dict(collections.Counter((r['State']+' '+r['Header']).strip() for r in rows))
            check(record['headers']==({'verified 1':244,'kept':8} if lang=='enUS' else {'verified 16':246,'opaque':8}),'table inventory')
            check(all(r['OppositeRejected']=='True' for r in rows if r['State']=='verified'),'opposite locale')
            record['fields']=lab_fields.scan(runpath,dest,v5.parent)
            coverage=record['fields']
            check(coverage['checked']==111 and not coverage['failed'] and coverage['summary']['changed']==227193 and coverage['summary']['tokenCandidates']==0,'fields')
            fp=runpath/'syntax.lua'
            fp.write_text(r'''for _,n in ipairs(arg)do local f=assert(io.open(n,"rb"));local s=f:read("*a"):gsub("^\239\187\191","");f:close();assert(load(s,n,"t",{})) end print(#arg)''')
            scripts=sorted(x.name for x in runpath.glob('candidate-*.lua'))
            record['compiled']=int(run(runpath,['lua',fp,*scripts]))
            check(record['compiled']==(46 if lang=='enUS' else 47),'host')
            record['tooltip']=run(runpath,['lua',src/'test556.lua']).strip()
            record['display']=run(runpath,['lua',src/'test560.lua',src/'Reviewed560.lua']).strip()
            record['cache']=lab_replay.replay(v5,root.parent/'samples',runpath)
            results[lang]=record['cache']['results']
            with (dest/'review.csv').open('w',encoding='utf-8-sig',newline='') as f:
                w=csv.writer(f);w.writerow(['kind','id','result'])
                for k,ids in record['cache']['unchangedIDs'].items():
                    for i in ids:w.writerow([k,i,'retained'])
            print(lang,record['headers'],coverage['summary'],record['display'],flush=True)
        check(results['enUS']==results['zhCN'],'display mismatch')
        checks=0
        for a in (tmp/'enUS').glob('*-translated.db2'):
            b=tmp/'zhCN'/a.name
            x=a.read_bytes();y=b.read_bytes()
            check(x[:168]==y[:168] and x[172:]==y[172:],'unexpected change beyond header '+a.name)
            checks+=1
        m['same_except_header']=checks
        check(checks==111,'dynamic count')
        files=list((tmp/'enUS').glob('candidate-*.lua'))
        check(all(sha(x)==sha(tmp/'zhCN'/x.name) for x in files),'shared script difference')
        m['same_scripts']=len(files)
        symbol=(tmp/'zhCN'/'candidate-5612369.lua').read_text('utf8')
        check('LOCALE_zhCN = true;' in symbol and 'UI_LOCALE = "zhCN";' in symbol and 'GetLocale =' not in symbol,'locale markers')
        m['locale_file']=sha(tmp/'zhCN'/'candidate-5612369.lua')
        print('results',results['zhCN'])
        print('evidence',suite)
if __name__=='__main__':audit()
