"""Compile bilingual Spell templates into bounded tooltip lookups. No client access."""
import csv,re,collections as co,hashlib,json,gzip,itertools
from pathlib import Path
from project import ROOT,SRC
from reviewed import display_changes
here=SRC/'Localization'
import os
inputs=Path(os.environ.get('OCTOCN_DATA',ROOT/'private'/'v5'))
data=inputs/'legacy5875/pre52/private'
def rows(name):
    with (data/(name+'.csv')).open(encoding='utf-8-sig',newline='') as f:
        yield from itertools.islice(csv.reader(f),1,None)
token=re.compile(r'\$[lg][^;$\n:]+:[^;$\n]+;|\$\{[^{}]*\}(?:\.\d+)?|\$(?:[*/][+-]?[\d.]+;)?\d*[a-zA-Z]\d*|\d+(?:,\d{3})*(?:\.\d+)?')
duration=re.compile(r'\$\d*d')
def quote(v):
    return '"'+''.join(('\\'+c if c in '"\\' else '\\%03d'%ord(c) if ord(c)<32 or ord(c)==127 else c) for c in v)+'"'
def canon(x):
    return re.sub(r'\s+',' ',x.strip()).replace(' sec.,',' sec,').replace(' sec. and ',' sec, and ').replace(' sec..',' sec.')
def lit(t):return re.sub(r'([%^$().[\]*+?\-])',r'%\1',t)
def variants(s,zh):
    values=[s]
    for t in dict.fromkeys(re.findall(r'\$[lg][^;$:\n]+:[^;$\n]+;',s)):
        opts=t[2:-1].split(':')
        if zh and len(set(opts))>1:return []
        values=list(dict.fromkeys(x.replace(t,w) for x in values for w in opts))
        if len(values)>8:return []
    return values
def paired(en,zh):
    # Expand both genders in lockstep, never infer a gender from numeric fields.
    g=r'\$g([^;$:\n]+):([^;$:\n]+);'
    zh=zh.replace('$ghis:her;的','其').replace('$ltarget:targets;','目标')
    if '2H ' in en and '双手' in zh and '2H ' not in zh:
        en=en.replace('2H ','\uE000H ')
    plural=r'\$l([^;$:\n]+):([^;$:\n]+);'
    if re.search(plural,en) and not variants(zh,True):
        for j in (1,2):
            yield from paired(re.sub(plural,lambda m:m[j],en),re.sub(plural,lambda m:m[j],zh))
        return
    for i in ([1,2] if re.search(g,en) else [None]):
        def subst(x):return re.sub(g,lambda m:m[i],x) if i else x
        opts=variants(subst(zh),True)
        if len(opts)==1:
            for e in variants(subst(en),False):yield e,opts[0]
from spell_templates import supplements,color
extra=re.compile(r'\$@spellicon\d+|\$@auracaster|\$<\w+>|\$j\d+g|\$sk\d+|\$PL|\$\d+/[\d.]*;[a-zA-Z]\d*|\$\d+(?![\da-zA-Z])|'+token.pattern)
basic=token
def rule(en,zh,extended=False):
    token=extra if extended else basic
    if extended:
        # Shared form descriptions include synonymous translations in the donor.
        if en.strip()=="The act of shapeshifting frees the caster of Polymorph and Movement Impairing effects." and zh.strip() in {
            "变身可以解除施法者身上的所有变形和移动限制效果。","变身可以使德鲁伊摆脱变形和移动限制效果。","变身会解除变形术和移动限制效果。"}:
            zh="变身可以解除施法者身上的变形和移动限制效果。"
        en=en.replace('$$444681s2','$444681s2').replace('$s$%','$s%').replace('$ s1%','$s1%')
        zh=zh.replace('$$444681s2','$444681s2').replace('$s$%','$s%').replace('$ s1%','$s1%')
        # Protect exact, matching color tags from digit parsing.
        tags=color.findall(en)
        if len(tags)>32:return
        for j,t in enumerate(dict.fromkeys(tags)):
            en=en.replace(t,chr(0xE100+j));zh=zh.replace(t,chr(0xE100+j))
    # Fractional templates such as 0.$/10;s1 render as a single decimal number.
    en=re.sub(r'(\$\d*d)\.(?=,|\.)',r'\1',canon(en))
    en=re.sub(r'(\$\d*d)\. and ',r'\1, and ',en)
    if re.findall(r'0\.(\$/\d+;\d*[a-zA-Z]\d*)',en)==re.findall(r'0\.(\$/\d+;\d*[a-zA-Z]\d*)',zh):
        en=en.replace("0.$/","$/");zh=zh.replace("0.$/","$/")
    if '$' in token.sub('',en+zh) or any(c in token.sub('',en+zh) for c in '|{}\x00\x01\x02') or not re.search('[一-鿿]',zh):return
    if not re.search(r'[A-Za-z]{2}',token.sub('',en)) or len(en.encode())>3000:return
    vals=co.defaultdict(list)
    pattern=['^'];i=count=0;types=''
    for m in token.finditer(en):
        k=m[0]
        if not extended and k.startswith('$') and not (k.startswith('\x24{') or re.fullmatch(r'\$(?:[*/][+-]?[\d.]+;)?\d*[a-zA-Z]\d*',k)):return
        if i and i==m.start() and not (extended and (types.endswith('I') or k.startswith('$@spellicon'))):return
        piece=en[i:m.start()]
        if piece.endswith('$') or (i and re.fullmatch(r'[.,]+',piece)):return
        pattern.append(lit(piece))
        special='I' if k.startswith('$@spellicon') else 'A' if k=='$@auracaster' else 'N'
        pattern.append({'I':'(|T[^|]+|t)','A':'([^|%c]+)','N':'([%d.,]+)'}[special])
        count+=1
        vals[k].append(count)
        types+=special
        if duration.fullmatch(k):
            pattern.append(' (%a+)')
            count+=1
            types+='U'
        i=m.end()
    pattern.extend([lit(en[i:]),'$'])
    if not extended and any(c in ''.join(pattern) for c in '|{}'):return
    if count>24 or len(''.join(pattern).encode())>3200:return
    if co.Counter(token.findall(en))!=co.Counter(token.findall(zh)):return
    # Each repeated field is consumed once, in occurrence order, including numeric literals.
    def sub(m):
        k=m[0];index=vals[k].pop(0)
        return '\x01%d\x02'%index
    out=token.sub(sub,zh.replace('\r\n','\n').strip())
    if '$' in out or not out or any(c in out for c in '|{}'):return
    pat=''.join(pattern).replace('\uE000H ','2H ')
    if extended:
        for j,t in enumerate(dict.fromkeys(tags)):
            pat=pat.replace(chr(0xE100+j),lit(t));out=out.replace(chr(0xE100+j),t)
    return pat,types,out
def compile_pack(audit=None):
    talents={int(v[2]):int(v[0]) for v in rows('天赋关联')}
    pools={};byid=co.defaultdict(list);seen=co.Counter();used=co.Counter();skip=co.Counter()
    ids=set();dynamic=co.Counter();links=[];unhandled=[];fields=co.defaultdict(list)
    canonical={};db={}
    spell_changes,items=display_changes()
    def add(key,r):
        j=pools.setdefault(r,len(pools)+1)
        if j not in byid[key]:byid[key].append(j)
    for kind,n,_,en,zh,*_ in rows('战斗说明比对'):
        if kind not in ('法术','光环'):continue
        id=int(n);seen[kind]+=1
        change=spell_changes.pop((id,kind),None)
        if change:
            if (en,zh)!=change[:2]:
                raise ValueError('Spell review source changed: '+n+' '+kind)
            zh=change[2]
        db[id,kind]=(en,zh)
        isTalent=kind=='法术' and id in talents
        rules=[rule(e,z) for e,z in paired(en,zh)]
        rules=[r for r in rules if r]
        if not rules:
            ref=re.fullmatch(r'\$@spell(desc|aura)(\d+)\.?',en.strip())
            if ref:links.append((id,kind,int(ref[2]),ref[1]))
            else:unhandled.append([kind,id])
            skip[kind]+=1
            continue
        used[kind]+=1
        if '$' in en:dynamic[kind]+=1
        if isTalent:ids.add(id)
        for r in rules:
            add(id if kind=="法术" else 4294967296+id,r)
            fields[id,kind].append(pools[r])
            if isTalent:
                # Shared node aliases may have several synonymous rank translations.
                # Merge only if the pattern, units and output slot order all agree.
                key=(-talents[id],r[0],r[1],tuple(re.findall(r'\x01\d+\x02',r[2])))
                add(-talents[id],canonical.setdefault(key,r))
    # Split rendering also applies to the legacy direct bank. Do not cross
    # language lines when line counts change or color spans are incomplete.
    for (sid,kind),(en,zh) in db.items():
        if (sid,kind) not in fields or '\n' not in en:continue
        a,b=en.splitlines(),zh.splitlines()
        if len(a)!=len(b):continue
        for x,y in zip(a,b):
            if not x.strip() or '|' in x+y:continue
            for left,right in paired(x,y):
                r=rule(left,right,extended=True)
                if not r:continue
                k=sid if kind=='法术' else 4294967296+sid
                add(k,r)
                if pools[r] not in fields[sid,kind]:fields[sid,kind].append(pools[r])
                if kind=='法术' and sid in talents:add(-talents[sid],r)
    # Only follow a whole-field reference. Never interpolate a partial spell or evaluate a formula.
    refs=0
    direct=fields
    for id,kind,dest,t in links:
        refkey=(dest,'法术' if t=='desc' else '光环')
        if refkey in direct and id!=dest:
            for ix in direct[refkey]:
                key=id if kind=="法术" else 4294967296+id
                if ix not in byid[key]:byid[key].append(ix)
            refs+=1
        else:unhandled.append([kind,id])
    import zlib
    base=inputs/'legacy5875/revision511/private/baseline/5613055.z'
    text=zlib.decompress(base.read_bytes()).decode().split('local cn8spell={',1)[1].split('\nlocal ',1)[0]
    lookup={int(i):(a,b) for i,a,b in re.findall(r'\[(\d+)\]=\{"([^"\n]+)","([^"\n]+)"\}',text)}
    coverage=co.Counter()
    for kind,sid in unhandled:
        key=(sid,kind)
        rs,status=supplements(db,lookup,key,paired,rule)
        if audit is not None:audit[key]=(status,rs,db[key])
        coverage[status]+=1
        for r in rs:add(sid if kind=='法术' else 4294967296+sid,r)
    names=co.defaultdict(set)
    for node,rank,sid,name,en,zh in rows('天赋关联'):
        names[name.strip()].add(int(node))
    for sid,english,zh in re.findall(r'\[(\d+)\]=\{"([^"\n]+)","([^"\n]+)"\}',text):
        if int(sid) in talents:
            for name in (english,zh):names[name.strip()].add(talents[int(sid)])
    for definition,sid,original,previous,reviewed,*rest in csv.reader((inputs/'replies/private/天赋名称核对.csv').open(encoding='utf-8-sig')):
        if sid.isdigit() and int(sid) in talents:
            for name in (original,previous,reviewed):
                if name.strip():names[name.strip()].add(talents[int(sid)])
    names.pop('',None)
    assert names['强化拳击']==names['Improved Pummel']=={102}
    if spell_changes:
        raise ValueError('Missing spell review inputs: '+str(sorted(spell_changes)))
    parts=['Reviewed560.lua','Quests570.lua','Roles570.lua','Items570.lua','Tooltip556.lua','Display5512.lua']
    source='\n'.join((here/name).read_text(encoding='utf-8-sig') for name in parts)
    marker='    -- REVIEWED_ITEM_NAMES'
    if source.count(marker)!=1:raise ValueError('Item review injection point changed')
    calls=['    item(%d,%s)'%(n,','.join(map(quote,values))) for n,values in sorted(items.items())]
    source=source.replace(marker,'\n'.join(calls))
    lines=['local cn556rules,cn556byid={},{};']
    def chunks(items):
        for i in range(0,len(items),1000):
            lines.append('(function(r,d)')
            lines.extend(items[i:i+1000])
            lines.append('end)(cn556rules,cn556byid);')
    chunks(['r[%d]={%s,%s,%s}'%(j,quote(p),quote(t),quote(z)) for (p,t,z),j in pools.items()])
    chunks(['d[%d]={%s}'%(id,','.join(map(str,rs))) for id,rs in sorted(byid.items())])
    lines.append('local cn558names={')
    for name,keys in sorted(names.items()):
        lines.append('[%s]={%s},'%(quote(name),','.join(map(str,sorted(keys)))))
    lines.append('};')
    pack=('\n'.join(lines)+'\n'+source).encode()
    meta=dict(talent_titles=len(names),rows=seen,direct=used,dynamic=dynamic,talent_ids=len(ids),talent_nodes=len({talents[i] for i in ids}),talent_missing=sorted(set(talents)-ids),references=refs,distinct=len(pools),max_bucket=max(map(len,byid.values())),supplement=coverage,unresolved=len(unhandled)-coverage["full"]-coverage["partial"],raw=len(pack),sha256=hashlib.sha256(pack).hexdigest())
    return gzip.compress(pack,compresslevel=9,mtime=0),meta
if __name__=='__main__':
    pack,meta=compile_pack()
    print(len(pack),json.dumps(meta,ensure_ascii=False)[:530])
