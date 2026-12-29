"""Match reference source to original archive entries by content, including line-ending variations."""
from lab_tools import *
from lab_evidence import rows
from lab_141 import ui
names=['Blizzard_SharedXMLGame/Tooltip/TooltipDataHandler.lua','Blizzard_SharedXMLGame/Blizzard_SharedXMLGame.toc',
       'Blizzard_GameTooltip/Mainline/GameTooltip.lua','Blizzard_GameTooltip/Blizzard_GameTooltip.toc',
       'Blizzard_PrivateAurasUI/Mainline/PrivateAurasTooltip.lua','Blizzard_PrivateAurasUI/Mainline/PrivateAurasTooltip.xml',
       'Blizzard_PrivateAurasUI/Shared/PrivateAurasTooltip.lua','Blizzard_PrivateAurasUI/Blizzard_PrivateAurasUI.toc',
       'Blizzard_AuraContainer/Mainline/Blizzard_AuraButtonTooltip.xml','Blizzard_AuraContainer/Blizzard_AuraButton.lua']
with stage('aura') as (tmp,m):
    wanted={}
    for name in names:
        body=(ui/name).read_text('utf-8-sig').rstrip('\n')
        for newline in ['\n','\r\n']:
            for bom in ('','\ufeff'):
                for suffix in ('',newline,newline*2):
                    b=(bom+body.replace('\n',newline)+suffix).encode()
                    wanted[hashlib.md5(b).hexdigest()]=(name,hashlib.sha256(b).hexdigest())
    (tmp/'requests.txt').write_text('\n'.join(str(int.from_bytes(bytes.fromhex(k)[:8],'little'))+'|'+k for k in wanted))
    exe=build(tmp,m,src/'LabAura.cs',resources=False)
    matches=run(tmp,[exe,fixture()]).splitlines()
    plan=next(out.glob('txn-zhCN-*-1-zhCN.txt'))
    en=rows(plan,'EN|'); zh=rows(plan)
    m['unchanged']={};m['modified']={};found=set()
    for line in matches:
        id,key,digest=line.split('|')
        name,h=wanted[key]
        check(digest in ('-',h),'reference mismatch')
        item=dict(id=id,decoded=digest!='-',sha256=digest)
        k='modified' if id in zh or id in en else 'unchanged'
        if k=='modified':item.update(enUS=en.get(id),zhCN=zh.get(id))
        m[k].setdefault(name,[]).append(item)
        found.add(name)
        print(k,id,name,digest!='-')
    m['no_exact_match']=sorted(set(names)-found)
    print('no exact match',m['no_exact_match'])
    check(names[0] in m['modified'] and any(x['id']=='5613055' and x['decoded'] for x in m['modified'][names[0]]),'expected host')
