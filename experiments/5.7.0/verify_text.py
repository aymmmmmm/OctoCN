"""Run the packaged Lua rules with synthetic frames, never a live client."""
from lab_tools import *
import compile_spells,test_templates
with stage('text') as (tmp,d):
    driver=build(tmp,d,src/'LabText570.cs')
    d['provider']=run(tmp,[driver]).strip()
    print(d['provider'],flush=True)
    for key,script,options in [('tooltip','test556.lua',[]),('display','test560.lua',[]),
              ('disabled','test560.lua',['off']),('matrix','lab_matrix.lua',[])]:
        d[key]=run(tmp,['lua',src/script,src/'Reviewed560.lua',*options]).strip()
        print(key,d[key],flush=True)
    check(d['tooltip']=='tooltip cases passed 46' and d['display']==d['disabled'] and
        d['matrix']=='mock state matrix passed 576','mock coverage')
    audit={}
    _,meta=compile_spells.compile_pack(audit)
    check(d['rule_hash']==meta['sha256'],'rules')
    d['templates']=test_templates.run(audit,tmp)
    print(d['templates'])
    d['matrix_sha']=sha(tmp/'matrix.csv')
    shutil.copyfile(tmp/'matrix.csv',out/'matrix.csv')
