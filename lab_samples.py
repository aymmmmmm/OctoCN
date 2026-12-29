"""Copy only the five read-only data inputs used for offline replay. Never execute their contents."""
from lab_tools import *

files=['Cache/ADB/enUS/DBCache.bin','Logs/Hotfix.log']+['Cache/WDB/enUS/'+k+'cache.wdb' for k in ['quest','creature','gameobject']]
def copy(client):
    root=fixture().parent/'samples'/'_forever_'
    check(not root.exists(),'existing sample')
    with stage('samples') as (tmp,m):
        m['data']=str(root)
        m['digests']={}
        for rel in files:
            f=client/'_forever_'/rel
            check(f.resolve()==f and f.is_file(),'unsafe sample')
            dest=root/rel;dest.parent.mkdir(parents=True,exist_ok=True)
            h=sha(f);shutil.copyfile(f,dest)
            check(h==sha(dest) and h==sha(f),'sample changed')
            m['digests'][rel]=h
if __name__=='__main__':copy(Path(sys.argv[1]).resolve())
