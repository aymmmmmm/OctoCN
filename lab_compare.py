"""Side-by-side R3 vs 5.6. No game text or cache contents are written into the comparison receipts."""
from lab_tools import *
from lab_replay import replay
import csv,collections
def responses(tmp,rows):
    stream=b''.join(('%s %d %d\n'%(k,i,len(b))).encode()+b for k,i,b in rows)
    lookup=r'''
    Enum={TooltipDataType={Item=0,Spell=1,Unit=2,Object=3,Talent=4},TooltipDataLineType={ItemName=7}}
    dofile('test-host.lua')
    local hex={}
    for i=0,255 do hex[string.char(i)]=string.format("%02X",i) end
    while true do
      local row=io.read("*l")
      if not row then break end
      local k,i,n=row:match("^(%a+) (%d+) (%d+)$")
      local text=io.read(tonumber(n))
      local out=OctoCN52Lookup(k,tonumber(i),text)
      print((out:gsub(".",hex)))
    end'''
    check(b'\x1a' not in stream,'input')
    a=subprocess.run(['lua','-e',lookup],input=stream,cwd=tmp,capture_output=True,timeout=180,creationflags=subprocess.CREATE_NO_WINDOW)
    check(a.returncode==0 and len(a.stdout.splitlines())==len(rows),'display replay')
    return [bytes.fromhex(s.decode('ascii')) for s in a.stdout.splitlines()]
def compare():
    r3=Path(os.environ['OCTOCN_R3']).resolve()
    reviewed=json.loads((r3/'dist/5.5.13-R3/code-review-684b5d16ba4a.json').read_bytes())
    check(reviewed['all_passed'] and all(sha(r3/n)==h for n,h in reviewed['sources'].items()),'R3 version')
    with stage('side-by-side') as (tmp,m):
        root=fixture()
        v5=Path(os.environ['OCTOCN_DATA'])
        records={};answers={}
        items=[]
        replay(v5,root.parent/'samples',tmp,items)
        rows=[(k,i,x.replace('\r\n','\n').encode('utf8')) for k,i,x in items]
        for label,source in [('r3',r3),('compat',src)]:
            info=m[label]={}
            exe=build(tmp,info,src/'LabCompare.cs',source=source,lab=False)
            lines=run(tmp,[exe,root]).splitlines()
            parsed=[s.split() for s in lines if s and s[0].isdigit()]
            records[label]={int(x[0]):x[1:] for x in parsed}
            check(len(records[label])==len(parsed) and all(len(x)==5 for x in parsed),'duplicate or truncated')
            info['counts']=collections.Counter(s[1] for s in parsed)
            info['tooltip']=run(tmp,['lua',source/'test556.lua']).strip()
            answers[label]=responses(tmp,rows)
            exe.rename(tmp/(label+'.exe'))
        check(m['r3']['rule_hash']==reviewed['rules']['sha256'],'R3 version')
        a,b=records['r3'],records['compat']
        m['lost']=sorted(a.keys()-b.keys())
        m['added']=sorted(b.keys()-a.keys())
        m['changed']=sorted(i for i in a.keys()&b.keys() if a[i]!=b[i])
        m['same']=collections.Counter(a[i][0] for i in a.keys()&b.keys() if a[i]==b[i])
        report=out/('paired-'+tmp.name[-12:]+'.csv')
        with report.open('x',encoding='utf-8-sig',newline='') as f:
            w=csv.writer(f);w.writerow(['id','type','state','r3_raw_sha256','compat_raw_sha256','r3_content','compat_content','r3_encoding','compat_encoding'])
            for i in sorted(a.keys()|b.keys()):
                left=a.get(i,['']*4);right=b.get(i,['']*4)
                w.writerow([i,left[0] or right[0],'lost' if i not in b else 'added' if i not in a else 'modified' if left!=right else 'same']+
                    [v for j in range(1,4) for v in (left[j],right[j])])
        m['report']=report.name
        m['replay']={'count':len(rows),'identical':0,'gained':[],'lost':[],'revised':[]}
        for (k,i,raw),old,new in zip(rows,answers['r3'],answers['compat']):
            if old==new:m['replay']['identical']+=1;continue
            m['replay']['gained' if old==raw else 'lost' if new==raw else 'revised'].append([k,i])
        print(m['r3']['counts'],m['compat']['counts'],m['same'],m['added'],m['changed'],m['lost'],m['replay'],flush=True)
        check(not m['lost'] and m['changed']==[5613055] and m['added']==[13200621],'resource regression')
        check(not m['replay']['lost'] and not m['replay']['revised'] and len(m['replay']['gained'])==18,'translation regression')
if __name__=='__main__':compare()
