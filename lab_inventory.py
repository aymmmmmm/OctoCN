"""Catalog original bilingual resources separately from installation outputs."""
from lab_tools import *
import csv,collections
def catalog(full):
    root=fixture()
    with stage('catalog') as (tmp,d):
        for name,file in [('Wide','wide')]+([('Inventory','inventory')] if full else []):
            exe=build(tmp,d,src/('Lab'+name+'.cs'),resources=False)
            d[name]=run(tmp,[exe,root]).splitlines()
            dest=out/(file+'-'+tmp.name[-12:]+'.csv')
            shutil.copyfile(tmp/(file+'.csv'),dest)
            d[file+'_csv']=dest.name
            d[file+'_driver']=sha(src/('Lab'+name+'.cs'))
            print(d[name][:7],flush=True)
            with dest.open(encoding='utf-8-sig') as f:
                counts=collections.Counter(('/'.join(row[k] for k in (['category','kind'] if full and name=='Inventory' else ['branch','shared','known','type','locale']))) for row in csv.DictReader(f))
                d[file+'_counts']=counts
            if name=='Inventory':check(sum(counts.values())==215374,'prod20 inventory')
            else:check(sum(counts.values())==2326,'wide')
            exe.rename(tmp/(file+'.exe'))
if __name__=='__main__':catalog('--full' in sys.argv)
