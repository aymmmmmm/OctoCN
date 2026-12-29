"""Exercise every new pattern through the Lua tooltip host with synthetic values."""
import re,subprocess,json
from compile_spells import quote,rule,paired,supplements

tokens={'([%d.,]+)':'N','(%a+)':'U','(|T[^|]+|t)':'I','([^|%c]+)':'A'}
def example(r):
    p,t,z=r
    assert p.startswith('^') and p.endswith('$')
    vals={};line=[];i=1
    while i<len(p)-1:
        if p[i]=='%':
            line.append(p[i+1]);i+=2
        elif p[i]=='(':
            pattern=next(s for s in tokens if p.startswith(s,i))
            k=len(vals)+1;kind=tokens[pattern];assert t[k-1]==kind
            v=dict(N=str(30+k),U='sec',I='|T12345:16:16|t',A='Anna')[kind]
            vals[k]=v
            if kind=='U':vals[k-1]+='秒'
            line.append(v);i+=len(pattern)
        else:
            line.append(p[i]);i+=1
    assert len(vals)==len(t)
    return ''.join(line),re.sub('\x01([0-9]+)\x02',lambda m:vals[int(m[1])],z)

def run(audit,folder,host='local tip=dofile("test-host.lua")'):
    tests=['Enum={TooltipDataType={Item=0,Spell=1,Unit=2,Object=3,Talent=4,UnitAura=5},TooltipDataLineType={ItemName=7}}',host,
    """local n,bad=0,0
local function check(id,kind,text,expected)
 local line={type=0}
 local data={id=id,type=kind,lines={{},line}}
 local y=tip({processingInfo={tooltipData=data}},line,text)
 n=n+1
 if y~=expected then
   bad=bad+1
   if bad<=8 then print('mismatch',id,kind,text:sub(1,85),y:sub(1,85),expected:sub(1,85)) end
 end
end"""]
    def add(i,k,x,y):
        tests.append('check(%d,%d,%s,%s)'%(i,k,quote(x),quote(y)))
    # Enumerate split EN/ZH lines from source independently of the rule list.
    # Iterating only the emitted rules would never notice a silent truncation.
    import compile_spells as c,spell_templates as t,zlib,collections
    db={(int(i),k):(e,z) for k,i,_,e,z,*_ in c.rows('战斗说明比对') if k in ('法术','光环')}
    src=zlib.decompress((c.inputs/'legacy5875/revision511/private/baseline/5613055.z').read_bytes()).decode().split('local cn8spell={',1)[1].split('\nlocal ',1)[0]
    names={int(i):(a,b) for i,a,b in re.findall(r'\[(\d+)\]=\{"([^"\n]+)","([^"\n]+)"\}',src)}
    # Test rendered values, including the non-damaging auras that shared a
    # rule with the reviewed Shadow damage rows in the original dictionary.
    from reviewed import display_changes
    spells,_=display_changes()
    for (sid,kind),(en,_,zh) in spells.items():
        generated=[rule(x,y) for x,y in paired(en,zh)]
        assert generated and all(generated),(sid,kind)
        for r in generated:
            add(sid,1 if kind=='法术' else 5,*example(r))
    for sid in (18652,45499):
        en,zh=db[sid,'光环']
        assert '生命值' in zh
        add(sid,5,*example(rule(en,zh)))
    multi=set();checks=set();watch=collections.Counter()
    for key,(state,rs,(e,z)) in audit.items():
        if state!='full':continue
        for a,b in t.expand(e,z,db,names,(key,)):
            if '\n' not in a:continue
            multi.add(key)
            assert len(a.splitlines())==len(b.splitlines()),key
            for x,y in zip(a.splitlines(),b.splitlines()):
                if '|' in x+y or not re.search('[A-Za-z]{3}',x) or not re.search('[一-鿿]',y):continue
                for en,zh in paired(x,y):
                    r=rule(en,re.sub(r'(\$\d+s\d+) +点',r'\1点',zh),extended=True)
                    if not r or (key,r) in checks:continue
                    assert r in rs,(key,r[0][:60])
                    checks.add((key,r))
                    if key[0] in (1293712,1318827,1319289):watch[key[0]]+=1
    assert len(multi)>=876 and watch=={1293712:5,1318827:8,1319289:14},watch
    for (i,k),(_,rs,_) in audit.items():
        for r in rs:add(i,1 if k=='法术' else 5,*example(r))
    add(1319289,1,"The act of shapeshifting frees the caster of Polymorph and Movement Impairing effects.","变身可以解除施法者身上的变形和移动限制效果。")
    add(1293712,1,"Mail","锁甲")
    add(1318827,1,"Restores 739 mana.","恢复739点法力值。")
    add(1318827,1,"Restores 16.5 mana.","恢复16.5点法力值。")
    add(1318827,5,"Restores 739 mana.","Restores 739 mana.")
    add(1318827,1,"Restores 739 health.","Restores 739 health.")
    add(364001,5,"|cFFffd200Hardcore|r","|cFFffd200专家模式|r")
    add(8394,5,"Increases ground speed by 60%.","地面移动速度提高60%。")
    add(1312670,1,"Returns you to Stormwind. Single-use.","将你送回暴风城。仅可使用一次。")
    add(433251,5,"12.5% increased damage taken from Static Arc.","受到静电弧光的伤害提高12.5%。")
    add(370548,1,"17 mana regen every 5 seconds.","每5秒恢复17点法力值。")
    add(364106,5,"Immune to snare effects.","对诱捕效果免疫。")
    add(364106,5,"Immune to snare and root effects.","对诱捕和定身效果免疫。")
    for i,k,x in [(8394,1,'Increases ground speed by 60%.'),(8394,5,'Increases ground speed by 3,4%.'),
                  (1312670,1,'Returns you to Goldshire. Single-use.'),(433251,5,'25% increased damage taken from Static Ice.'),
                  (370308,5,'Controlled by |Hspell:1|h[A]|h.'),(370308,5,'Controlled by |T123:16|t.')]:
        add(i,k,x,x)
    tests.append('print(n,bad); assert(bad==0)')
    p=subprocess.run(['lua','-'],input='\n'.join(tests).encode(),cwd=folder,capture_output=True,creationflags=getattr(subprocess,'CREATE_NO_WINDOW',0))
    if p.returncode:raise AssertionError((p.stdout+p.stderr).decode('utf8','replace')[:1700])
    for src,why in [('$@spelldesc1','cycle'),('$@spelldesc2','missing description')]:
        key=(1,'法术')
        assert supplements({key:(src,src)},{},key,paired,rule)==([],why)
    assert not rule('Damage $s1','$s2点伤害',extended=True)
    return dict(lua=int(p.stdout.split()[-2]),negative_compile=3,multiline=len(multi),split_rules=len(checks),focus_lines=dict(watch))

