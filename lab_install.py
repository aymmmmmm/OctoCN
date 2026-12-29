"""Install/verify/restore on the physical isolated fixture created by lab_copy. No user path argument."""
import sys
from lab_tools import *
def install(modes):
    root=fixture()
    with stage('install') as (tmp,m):
        if '--exercise' in modes:
            modes.remove('--exercise')
            check([s for s in modes if not s.startswith('--')]==['enUS','zhCN'],'expected enUS zhCN')
            (tmp/'exercise').touch()
            (tmp/'fault').touch()
            m['exercise']=True
        if '--fault' in modes:
            modes.remove('--fault')
            check([t for t in modes if not t.startswith('--')]==['enUS','zhCN'],'fault requires enUS zhCN')
            m['fault']='index 4'
            (tmp/'fault').touch()
        if '--zh-origin' in modes:
            modes.remove('--zh-origin')
            check([t for t in modes if not t.startswith('--')]==['zhCN'],'zh-origin requires zhCN')
            (tmp/'zh-origin').touch()
            m['synthetic_zh_origin']=True
        if '--compat-art' in modes:
            modes.remove('--compat-art')
            (tmp/'donor-compat').touch()
            m['compat_art']=True
        if '--donor' in modes:
            modes.remove('--donor')
            check((root.parent/'donor'/'.build.info').is_file(),'missing donor fixture')
            (tmp/'use-donor').touch()
            m['donor']=True
        check(modes and all(s in ('enUS','zhCN') for s in modes) and all(a!=b for a,b in zip(modes,modes[1:])),'unsupported sequence')
        exe=build(tmp,m,src/'LabInstall.cs',additional=[src/'LabBranch.cs',src/'LabPlay.cs'])
        m['branch_audit']=sha(src/'LabBranch.cs');m['play_audit']=sha(src/'LabPlay.cs')
        m['modes']=modes
        name='-'.join(modes)+'-'+tmp.name[-12:]
        log=out/('txn-'+name+'.log')
        m['log']=log.name
        info=root/'.build.info'
        check(sha(info)==sha(root.parent/'reference'/'.build.info'),'original metadata required')
        store=root/'OctoCN-Community5512'
        def idle():return not any((store/file).exists() for file in ('active.txt','pending.txt','switch-r2.txt'))
        check(idle(),'stale journal')
        base=info.read_bytes()
        mimic=None
        residues={}
        try:
            for marker in [root/'forever.torrent.aria2',root/'Data/data/update.part']:
                check(marker.parent in (root,root/'Data/data') and not marker.exists() and plain(marker.parent),'fixture markers')
                with marker.open('xb') as f:f.write(('residue-'+tmp.name).encode())
                os.utime(marker,(1650000000,1650000000))
                residues[marker]=(sha(marker),marker.stat().st_mtime_ns)
            m['markers']=[str(p) for p in residues]
            if m.get('synthetic_zh_origin'):
                check(base.count(b'enUS text?')==1 and b'enUS speech?' in base,'tags')
                mimic=base.replace(b'enUS text?',b'zhCN text?')
                info.write_bytes(mimic)
                check(info.read_bytes()==mimic,'synthetic tags')
            with log.open('xb') as f:
                a=subprocess.run([exe,root,*modes],cwd=tmp,stdout=f,stderr=subprocess.STDOUT,timeout=12500,creationflags=subprocess.CREATE_NO_WINDOW)
        finally:
            for p,(h,mtime) in residues.items():
                check(p.parent in (root,root/'Data/data') and plain(p) and p.resolve()==p and sha(p)==h and p.stat().st_mtime_ns==mtime,'marker changed')
                p.unlink()
            m['retained_markers']=len(residues)
            m['marker_cleanup']=all(not p.exists() for p in residues)
            if mimic is not None:
                check(fixture()==root and idle() and info.read_bytes()==mimic,'preserve interrupted synthetic run for diagnosis')
                info.write_bytes(base)
                m['reverted_zh_fixture']=info.read_bytes()==base
                check(m['reverted_zh_fixture'],'original restored')
        print(log.name,log.read_text(encoding='utf8',errors='replace')[-1200:],flush=True)
        for p in [*tmp.glob('*.txt'),*tmp.glob('*.csv')]:
            shutil.copyfile(p,out/('txn-'+name+'-'+p.name))
        a.check_returncode()
        check(log.read_text(encoding='utf8').count('mock launch end')==len(modes),'mock starts')
        if m.get('exercise'):
            content=log.read_text(encoding='utf8')
            check(all(token in content for token in ('verified automatic compatibility','verified prior enUS after failure','verified enUS fallback','scan zhCN','scan enUS','recovered comparison')),'exercise coverage')
        if m.get('fault'):check('verified prior enUS after failure' in log.read_text(encoding='utf8'),'previous overlay')
        check(idle() and info.read_bytes()==base,'restore')
        check('exact baseline' in log.read_text(encoding='utf8',errors='replace'),'rollback')
if __name__=='__main__':install(sys.argv[1:] or ['enUS','zhCN','enUS'])
