"""Compile only paired, bounded text variants. No game expression evaluation."""
import re


# Names and descriptions use separate namespaces. Icons are passed through verbatim.
ref=re.compile(r'\$@spell(desc|aura|name|tooltip)(?:<(\d+)>|(\d+))')
color=re.compile(r'\|[cC](?:[0-9a-fA-F]{8}|n[A-Z0-9_]+:)|\|[rR]')
manual={
 'Test':'测试',
 'Deals $w1% of your maximum health every $t1 sec.\n\nFor testing purposes only, of course.':'每$t1秒造成相当于你最大生命值$w1%的伤害。\n\n当然，仅供测试。',
 'Deal $s1% of your maximum health every $t1 sec.\n\nFor testing purposes only, of course.':'每$t1秒造成相当于你最大生命值$s1%的伤害。\n\n当然，仅供测试。',
 'Summons a Testing Totem with $s1 health at your feet for $d that rapidly attacks an enemy within $22048r yards for $22048s1 Fire damage.':'在脚下召唤一个拥有$s1点生命值的测试图腾，持续$d。图腾会快速攻击$22048r码内的一个敌人，造成$22048s1点火焰伤害。',
 'TEST Scorch the enemy for $s1 Fire damage.':'测试：灼烧敌人，造成$s1点火焰伤害。',
 'Debug launches a bolt of frost at the enemy, causing $s2 Frost damage and slowing movement speed by $s1% for $d.':'调试：向敌人发射寒冰箭，造成$s2点冰霜伤害，并使其移动速度降低$s1%，持续$d。',
 'DEBUG\nAssist a raid when it wipes.  For use on Test Realms only.':'调试\n在团队团灭时提供帮助。仅限测试服务器使用。',
 'Draining $s2 mana from enemies every $t2. Mana regeneration reduced by $ s1%.':'每$t2从敌人身上吸取$s2点法力值。法力回复降低$ s1%。',
 'Increases damage done by Shadow spells and effects by up to $s1 and converts physical damage into Shadow damage.NOTE: 2nd Effect uses aura name 4 for Dummy application. Misc Value should determine the class of damage the physical is converted to (ex: 32 = Shadow).':'暗影法术和效果造成的伤害最多提高$s1点，并将物理伤害转化为暗影伤害。注：第2个效果使用光环名称4作为占位，杂项值指定转化后的伤害类型（例如32代表暗影）。',
 '[NYI] Grants you a shield which absorbs up to $s1 damage over $d. Fire damage is reduced by $s2% while the shield is active.':'[尚未实装] 为你施加一个持续$d的护盾，最多吸收$s1点伤害。护盾生效期间受到的火焰伤害降低$s2%。',
 'Provides a mountain of tradeskill materials to test tradeskills, as well as money and tokens needed to purchase recipes and materials.':'提供大量专业技能测试材料，以及购买配方和材料所需的金钱和代币。',
 'Answering player tickets.':'正在处理玩家提交的问题。',
 'Show a test of faith to the Wind Spirit.':'向风之灵展示你的信仰。',
 'Spawns 12 Blood Ravens (display id 20496) next to random players in 100 yds radius.':'在100码范围内的随机玩家身旁召唤12只血鸦（显示编号20496）。',
 'Place aoe on target player that deals $s1 fire damage every 1 second, 10 yard radius':'在目标玩家所在位置施放范围技能，每1秒对10码内的目标造成$s1点火焰伤害。',
}
def bracket(s,i):
    if s[i:i+1]!='[':raise ValueError('missing branch')
    depth=1
    for j in range(i+1,len(s)):
        depth+=(s[j]=='[')-(s[j]==']')
        if depth==0:return s[i+1:j],j+1
    raise ValueError('unterminated branch')

def first(s):
    m=re.search(r'\$\?|\$@expandkey\[',s)
    if not m:return
    at=m.start()
    if s.startswith('$@expandkey',at):
        yes,end=bracket(s,at+11)
        return ('expandkey',),[s[:at]+v+s[end:] for v in (yes,'')]
    cond=[];options=[];p=at+1
    while s[p:p+1]=='?':
        k=s.index('[',p)
        tag=s[p+1:k].strip()
        if not tag or len(tag)>128 or ']' in tag:raise ValueError('condition')
        cond.append(tag)
        v,p=bracket(s,k);options.append(v)
        while p<len(s) and s[p].isspace():p+=1
    v,p=bracket(s,p);options.append(v)
    return tuple(cond),[s[:at]+v+s[p:] for v in options]

def branches(e,z):
    if '$?$w=1 flawless [duel][duels]' in e:
        e=e.replace('$?$w=1 flawless [duel][duels]','flawless $?$w=1[duel][duels]')
    # The level comparisons are correlated, not a Cartesian product.
    if e.count('?$PL')>8 and z.count('?$PL')>8:
        def at_level(s,level):
            for _ in range(32):
                x=first(s)
                if not x:return s
                for k,tag in enumerate(x[0]):
                    m=re.fullmatch(r'\$PL([<>])(\d+)',tag)
                    if not m:raise ValueError('level condition')
                    if (level<int(m[2]) if m[1]=='<' else level>int(m[2])):break
                else:k=-1
                s=x[1][k]
            raise ValueError('level limit')
        if re.findall(r'\?\$PL[<>]\d+',e)!=re.findall(r'\?\$PL[<>]\d+',z):raise ValueError('level mismatch')
        return list(dict.fromkeys((at_level(e,i),at_level(z,i)) for i in range(1,101)))
    todo=[(e,z)];done=[]
    for _ in range(96):
        if not todo:return done
        a,b=todo.pop()
        x,y=first(a),first(b)
        if not x and not y:done.append((a,b));continue
        if not x or not y or x[0]!=y[0]:raise ValueError('condition mismatch')
        todo.extend(zip(x[1],y[1]))
        if len(todo)+len(done)>32:raise ValueError('branch limit')
    raise ValueError('branch limit')

def expand(e,z,db,names,stack):
    if len(stack)>5:raise ValueError('depth')
    e=e.replace('\r\n','\n');z=z.replace('\r\n','\n')
    if e==z:z=manual.get(e,z)
    for a,b in branches(e,z):
        left=list(ref.finditer(a));right=list(ref.finditer(b))
        key=lambda m:(m[1],int(m[2] or m[3]))
        if list(map(key,left))!=list(map(key,right)):raise ValueError('reference mismatch')
        if len(left)>12:raise ValueError('reference limit')
        pairs=[('','')];i=j=0
        for x,y in zip(left,right):
            kind,n=key(x)
            if kind=='name':
                if n not in names:raise ValueError('missing name')
                variants=[names[n]]
            else:
                target=(n,'法术' if kind in ('desc','tooltip') else '光环')
                if target not in db:raise ValueError('missing description')
                if target in stack:raise ValueError('cycle')
                variants=list(expand(*db[target],db,names,stack+(target,)))
            if len(pairs)*len(variants)>32:raise ValueError('expansion limit')
            pairs=[(u+a[i:x.start()]+v,w+b[j:y.start()]+t) for u,w in pairs for v,t in variants]
            i=x.end();j=y.end()
            if any(len(u)+len(w)>9000 for u,w in pairs):raise ValueError('length')
        for u,w in pairs:
            yield u+a[i:],w+b[j:]

def supplements(db,names,key,paired,compile_rule):
    e,z=db[key];full=set();parts=set();reason='unsupported';miss=0
    def add(a,b,out):
        if not a.strip() and not b.strip():return True
        if color.findall(a)!=color.findall(b):return False
        if '|' in color.sub('',a+b):return False
        if re.findall(r'\$@spellicon\d+',a)!=re.findall(r'\$@spellicon\d+',b):return False
        # cn51Parts unwraps one color tag before dispatch and restores it on return.
        wrap=r'\|c[\da-fA-F]{8}([^|]+)\|r'
        left,right=re.fullmatch(wrap,a.strip()),re.fullmatch(wrap,b.strip())
        if left and right and len(a.encode())<=600:a,b=left[1],right[1]
        found=False
        for x,y in paired(a,b):
            r=compile_rule(x,re.sub(r'(\$\d+s\d+) +点',r'\1点',y),extended=True)
            if r:
                out.add(r);found=True
        return found
    try:
        for a,b in expand(e,z,db,names,(key,)):
            if not add(a,b,full):miss+=1
            if '\n' in a and len(a.splitlines())==len(b.splitlines()):
                for x,y in zip(a.splitlines(),b.splitlines()):
                    if x.strip():add(x,y,parts)
    except ValueError as ex:
        reason=str(ex);miss+=1
    # Large independent optional lists cannot be expanded as a power set.
    # Only add complete, unambiguous lines from corresponding clauses.
    if reason in ('branch limit','expansion limit','missing description','reference limit'):
        def pieces(s):
            blocks=re.split(r'\$\?([a-z]+\d+|\$W\d+!=0)\s*\[([^\[\]]*)\]\[\]',s)
            return blocks
        xs,ys=pieces(e),pieces(z)
        if len(xs)==len(ys) and xs[1::3]==ys[1::3]:
            for a,b in zip(xs[::3]+xs[2::3],ys[::3]+ys[2::3]):
                if not a.strip():continue
                try:
                    for u,v in expand(a,b,db,names,(key,)):
                        if len(u.splitlines())==len(v.splitlines()):
                            for x,y in zip(u.splitlines(),v.splitlines()):add(x,y,parts)
                except ValueError:continue
    if (miss or not full) and '\n' in e and len(e.splitlines())==len(z.splitlines()):
        for x,y in zip(e.splitlines(),z.splitlines()):
            if not x.strip() or '$?' in x+y or '$@expandkey' in x+y:continue
            try:
                for a,b in expand(x,y,db,names,(key,)):add(a,b,parts)
            except ValueError:pass
    # Branch products are bounded during expansion. Never discard valid standalone
    # lines after reaching an unrelated whole-description count.
    chosen=sorted(full)+sorted(parts-full)
    if len(chosen)>1024:raise ValueError('oversized rule set '+str(key))
    if not chosen:
        if reason=='unsupported':
            if not e.strip() or not re.search('[A-Za-z]',e) or e.strip()=='$d':reason='no text'
            elif e.strip() in ('$@spellaura','$@null\r\n$@null'):reason='invalid reference'
            elif e==z:reason='placeholder or debug'
        return [],reason
    return chosen,('full' if full and not miss else 'partial')

