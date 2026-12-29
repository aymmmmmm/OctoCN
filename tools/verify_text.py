"""Run the packaged Lua rules with synthetic frames, never a live client."""
from lab_tools import *
import compile_spells,test_templates
with stage('text') as (tmp,d):
    driver=build(tmp,d,CS_TESTS/'LabText570.cs')
    d['provider']=run(tmp,[driver]).strip()
    print(d['provider'],flush=True)
    for key,script,options in [('tooltip','test556.lua',[]),('display','test560.lua',[]),
              ('disabled','test560.lua',['off']),('matrix','lab_matrix.lua',[]),('locale','locale_model.lua',[]),('dictionary','Dictionary565.lua',[])]:
        d[key]=run(tmp,['lua',LUA_TESTS/script,SRC/'Localization'/'Reviewed560.lua',*options]).strip()
        print(key,d[key],flush=True)
    check(d['tooltip']=='tooltip cases passed 46' and d['display']==d['disabled']=='display checks passed 4010' and
        d['matrix']=='mock state matrix passed 576' and
        d['locale'].split()==['simulated','locale','cases','192'] and
        d['dictionary'].split('totals')[-1].split()==['15857','13077334','113701','113671','0','30','0','30'],'mock coverage')
    d['host']=run(tmp,['lua',LUA_TESTS/'host_cases.lua',LUA_TESTS/'Host141.lua']).strip()
    check(d['host']=='synthetic host cases passed 14','host API and fallback')
    audit={}
    _,meta=compile_spells.compile_pack(audit)
    check(d['rule_hash']==meta['sha256'],'rules')
    d['templates']=test_templates.run(audit,tmp)
    check(d['templates']['lua']==3793 and d['templates']['negative_compile']==3,'template coverage')
    print(d['templates'])
    d['matrix_sha']=sha(tmp/'matrix.csv')
    shutil.copyfile(tmp/'matrix.csv',out/'matrix.csv')
