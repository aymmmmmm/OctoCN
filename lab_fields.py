import re,struct,json,hashlib,csv,collections
from pathlib import Path
def md(x):return hashlib.md5(x).digest()
def u(d,p):return struct.unpack_from('<I',d,p)[0]
def scan(tmp,out,base):
    global schema,byid
    schema=json.loads((base/'70938-layouts.json').read_bytes())
    byid={int(x):t['table'] for x,t in schema.items()}
    # Reuse just the offline table parser. Skip the old script's global game paths.
    decoder=(base/'wdc70938.py').read_text(encoding='utf8')
    exec('class Table:'+decoder.split('class Table:',1)[1].split(' def merge(',1)[0],globals())
    english=re.compile('[a-zA-Z]{3}')
    han=re.compile('[\u3400-\u9fff]')
    token=re.compile(r'\$(?:[GgLlBbNRC]|@[a-zA-Z]+\d+|\d*[a-zA-Z]+\d*)|%(?:\d+\$)?[-+.0-9]*[diufgs]')
    errors=[];data=[]; flagged=[]; labels=[]; samples=[]; items={}
    for f in sorted(tmp.glob('*-orig.db2')):
        fid=int(f.stem.split('-')[0])
        try:
            a=Table(f.read_bytes(),fid)
            b=Table((tmp/f'{fid}-translated.db2').read_bytes(),fid)
            if fid in (1572924,1273408):items[fid]=(a,b)
            assert a.ids==b.ids and a.copies==b.copies and a.core()==b.core(),'ID, copy or core mismatch'
            if a.sec>1:assert a.d[a.limit:]==b.d[b.limit:],'secondary sections changed'
            if not a.textcols:assert a.d[:168]+a.d[172:]==b.d[:168]+b.d[172:]
            cnt=collections.Counter()
            for j,id in enumerate(a.ids if a.textcols else []):
                if a.end:assert a.sparse(j)[1]==b.sparse(j)[1],'numeric tail'
                for col,(x,y) in enumerate(zip(a.strings(j),b.strings(j))):
                    if not x.strip():continue
                    cnt['nonempty']+=1
                    if x!=y:
                        cnt['changed']+=1
                        if sorted(token.findall(x))!=sorted(token.findall(y)):
                            cnt['token_diff']+=1
                            flagged.append([fid,a.name,id,col,x[:350],y[:350],' '.join(token.findall(x)),' '.join(token.findall(y))])
                    if han.search(y):cnt['han']+=1
                    elif english.search(y):
                        cnt['latin_only']+=1
                        if cnt['latin_only']<=3 and len(y)<140:samples.append([fid,a.name,id,col,y])
                    if x.strip().lower() in ['local','locale','simplified chinese','chinese (simplified)','english (us)','english (united states)','english','text language','languages','language','exit game','dun morogh'] and a.name in ['GlobalStrings','Locale','AreaTable']:labels.append([a.name,id,col,x,y])
            data.append([fid,a.name,a.n,a.total,len(a.textcols),*[cnt[k] for k in ['nonempty','changed','han','latin_only','token_diff']]])
        except Exception as e:errors.append([fid,byid.get(fid),repr(e)])
    for name,header,rows in [('fields','fid table rows0 rowsTotal cols nonempty changed hasHan latinNoHan tokenCandidates',data),('format-review','fid table rowId col original result before after',flagged),('sample','fid table rowId col result',samples)]:
        with (out/(name+'.csv')).open('w',encoding='utf-8-sig',newline='') as f:
            w=csv.writer(f)
            w.writerow(header.split())
            for row in rows:w.writerow(["'"+x if isinstance(x,str) and x.startswith(('=','+','-','@','\t','\r')) else x for x in row])
    a,b=items[1572924];c,d=items[1273408];pairs=collections.Counter();mismatches=[]
    for id in sorted((a.pos.keys()|a.copies.keys())&(c.pos.keys()|c.copies.keys())):
        x,y=a.lookup(id)[4],c.lookup(id)[0]
        t,v=b.lookup(id)[4],d.lookup(id)[0]
        pairs[('sameSource' if x==y else 'diffSource')+('SameOutput' if t==v else 'DiffOutput')]+=1
        if t!=v:mismatches.append([id,x,y,t,v])
    with (out/'item-pairs.csv').open('w',encoding='utf-8-sig',newline='') as f:
        w=csv.writer(f);w.writerow(['id','displayEN','searchEN','displayCandidate','searchCandidate'])
        for row in mismatches:w.writerow(["'"+x if isinstance(x,str) and x.startswith(('=','+','-','@')) else x for x in row])
    return dict(checked=len(data),failed=errors,labels=labels,pairs=pairs,summary=dict(zip(['nonempty','changed','hasHan','latinNoHan','tokenCandidates'],[sum(row[k] for row in data) for k in range(5,10)])))
