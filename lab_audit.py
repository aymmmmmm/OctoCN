"""Reproducible source-tree audit. Runs writers serially against a single disposable copy."""
import argparse,json,os,sys,subprocess,tempfile,uuid
from pathlib import Path
from lab_copy import clean,make,plain,verify,sha,check

def script(folder,name,*args):
    path=Path(__file__).with_name('lab_'+name+'.py')
    print('运行',path.name,flush=True)
    with (folder/(name+'-'+uuid.uuid4().hex[:10]+'.log')).open('xb') as log:
        p=subprocess.run([sys.executable,'-X','utf8','-u','-B',path,*args],cwd=path.parent,
            creationflags=subprocess.CREATE_NO_WINDOW,stdout=log,stderr=subprocess.STDOUT)
        print(log.name,flush=True)
        p.check_returncode()

def execute(client,art,folder,with_samples,legacy556):
    check(sys.platform=='win32' and sys.version_info>=(3,12),'Windows Python 3.12+')
    check(not folder.exists() and folder.parent.is_dir(),'use a new output directory')
    for path in [client,art]:
        if path:check(path.is_dir() and not folder.is_relative_to(path),'output inside source')
    check(all(os.environ.get(k) for k in ('OCTOCN_INPUT','OCTOCN_DATA','OCTOCN_R3')),'set development inputs')
    folder.mkdir()
    os.environ['OCTOCN_AUDIT']=str(folder)
    receipt=folder/'isolation.json'
    key=uuid.uuid4().hex[:16]
    tmp=Path(tempfile.gettempdir()).resolve()/('Octo56-'+key)
    data=dict(token=key,work=str(tmp),ready=False,cleaned=False,passed=False)
    def record():
        receipt.write_text(json.dumps(data,ensure_ascii=False,indent=2),encoding='utf8')
    record()
    tmp.mkdir()
    (tmp/'.owner').write_text(key,encoding='ascii')
    try:
        make(client,data,record)
        if legacy556:script(folder,'legacy','copy',client)
        if art:
            script(folder,'donor',art)
            script(folder,'video')
        if with_samples:script(folder,'samples',client)
        script(folder,'inventory','--full')
        script(folder,'scripts')
        script(folder,'faults')
        script(folder,'upgrade')
        if with_samples:
            script(folder,'review')
            script(folder,'compare')
            reviews=[f for f in folder.glob('review-*') if f.is_dir()]
            check(len(reviews)==1,'one review')
            script(folder,'gaps',reviews[0].name)
        script(folder,'install','--fault','enUS','zhCN')
        script(folder,'install','zhCN')
        flags=['--donor'] if art else []
        script(folder,'install','--zh-origin',*flags,'zhCN')
        script(folder,'install',*flags,'enUS','zhCN','enUS')
        if legacy556:script(folder,'legacy','apply')
        if art:script(folder,'install','--donor','--compat-art','enUS')
        verify(data)
        data.update(verified_after=True,passed=True)
        record()
    except BaseException as ex:
        data['error']=str(ex);record()
        raise
    finally:
        clean(data,record)

def summarize(folder):
    receipt=folder/'isolation.json'
    base=json.loads(receipt.read_bytes())
    check(base.get('ready') and len(base.get('originals',{}))==121,'sample')
    check(base['originals']==json.loads(Path(__file__).with_name('lab-base-70938.json').read_bytes()),'base digests')
    paths=sorted(folder.glob('run-*.json'),key=lambda x:x.stat().st_mtime)
    latest={}
    for p in paths:
        if not plain(p):raise RuntimeError('unsafe receipt')
        row=json.loads(p.read_bytes())
        if not row.get('passed'):continue
        check(row['cleaned'] and not Path(row['temp']).exists(),'unclean helper '+p.name)
        stage=row['stage']
        if stage=='install':
            stage+=' '+(' '.join(row['modes']))+(' fault' if row.get('fault') else '')+(' synthetic' if row.get('synthetic_zh_origin') else '')+(' art' if row.get('donor') else '')
            log=(folder/row['log']).read_text('utf8')
            check('exact baseline' in log,'restore '+p.name)
        latest[stage]=p.name
    print(json.dumps(dict(last_successes=latest,base_verified=base.get('verified_after',False),base_cleaned=base['cleaned']),ensure_ascii=False,indent=2))

if __name__=='__main__':
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument('--output',type=Path,required=True)
    p.add_argument('--client',type=Path)
    p.add_argument('--art',type=Path)
    p.add_argument('--legacy-556',action='store_true',help='include the matching installed 5.5.6 transaction')
    p.add_argument('--samples',action='store_true',help='include five data cache/log files for display replay')
    p.add_argument('--summary',action='store_true',help='read existing receipts only')
    a=p.parse_args()
    folder=a.output.resolve()
    if not a.summary:
        if not a.client:p.error('--client required for a new audit')
        execute(a.client.resolve(),a.art.resolve() if a.art else None,folder,a.samples,a.legacy_556)
    summarize(folder)
