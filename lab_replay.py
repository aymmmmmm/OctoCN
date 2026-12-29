"""Read the existing cache files as data only. No cache text in the report."""
import re,struct,subprocess,hashlib
from collections import Counter,defaultdict
def need(test,msg):
    if not test:raise ValueError(msg)
def u(b,p):return struct.unpack_from('<I',b,p)[0]
def replay(v5,client,tmp,collect=None):
    for file,start,end in [('builder/session_evidence.py','SPECS=','def item_pairs'),('legacy5875/audit509/replay_all.py','def wdb(','def main('),('next/quest_notes.py','def decode_fields(','def run_notes(')]:
        part=(v5/file).read_text(encoding='utf8')
        exec(part[part.index(start):part.index(end)],globals())
    base=client/'_forever_'
    paths=[base/'Cache/ADB/enUS/DBCache.bin',base/'Logs/Hotfix.log']+[base/'Cache/WDB/enUS'/(k+'cache.wdb') for k in ['quest','creature','gameobject']]
    before=[hashlib.sha256(p.read_bytes()).digest() for p in paths]
    db,tally,n=decode(paths[0].read_bytes(),paths[1].read_bytes())
    samples=[]
    def take(key,id,x):
        if re.search('[a-zA-Z]',x) and not re.search('[一-鿿]',x):samples.append((key,id,x))
    for t,k,j in [('ItemSparse','item',4),('SpellName','spell',0)]:
        for id,(s,fs,*_) in db[t].items():
            if s==1:take(k,id,fs[j])
    counts={};bad=Counter()
    for p in paths[2:]:
        rows=wdb(p,'enUS');counts[p.name]=len(rows)
        for id,row in rows.items():
            try:
                if p==paths[2]:
                    for f,t in decode_fields(row,{}).items():
                        take({'description':'story','title':'title','objective':'objective','extra':'progress'}[f],id,t)
                elif p==paths[3]:
                    need(row[4]>=2 and row[row[4]+14]==0,'name')
                    take('npc',id,row[15:row[4]+14].decode())
                else:
                    val=row[8:].split(b'\0',1)[0].decode()
                    if val.isprintable() and not val.startswith('Grave of '):take('object',id,val)
            except (UnicodeError,ValueError,IndexError):bad[p.name]+=1
    need(before==[hashlib.sha256(p.read_bytes()).digest() for p in paths],'sample changed')
    if collect is not None:collect.extend(samples);return
    lua=r"""
    Enum={TooltipDataType={Item=0,Spell=1,Unit=2,Object=3,Talent=4},TooltipDataLineType={ItemName=7}}
    dofile('test-host.lua')
    while true do
      local s=io.read("*l")
      if not s then break end
      local k,id,n=s:match("^(%a+) (%d+) (%d+)$")
      local x=io.read(tonumber(n))
      local y=OctoCN52Lookup(k,tonumber(id),x)
      print(y==x and 0 or y:find("[\228-\233][\128-\191][\128-\191]") and 1 or 2)
    end
    """
    # Use binary-safe input on Windows. Normalize CRLF before computing byte lengths for the text stream.
    stream=b''.join(('%s %d %d\n'%(k,id,len(x.replace('\r\n','\n').encode()))).encode()+x.replace('\r\n','\n').encode() for k,id,x in samples)
    assert b'\x1a' not in stream
    a=subprocess.run(['lua','-e',lua],input=stream,cwd=tmp,capture_output=True,timeout=120,creationflags=subprocess.CREATE_NO_WINDOW)
    result=a.stdout.splitlines()
    need(a.returncode==0 and len(result)==len(samples),'stream or Lua failure')
    out=defaultdict(Counter);missing=defaultdict(list)
    for (k,id,x),v in zip(samples,result):
        out[k]['candidates']+=1
        out[k][{b'0':'unchanged',b'1':'hasHan',b'2':'other'}[v]]+=1
        if v==b'0':missing[k].append(id)
    return dict(events=n,valid={k:tally[k]['VALID'] for k in db},records=counts,parseSkipped=bad,results=out,unchangedIDs={k:sorted(ns) for k,ns in missing.items()})
