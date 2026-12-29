from lab_tools import *
with stage('p0') as (tmp,d):
    prog=build(tmp,d,src/'LabScripts.cs')
    d['scripts']=run(tmp,[prog,fixture()]).splitlines()
    d['can_shift']=sum(' True ' in s for s in d['scripts'])
    d['negative_cases']=len(d['scripts'])*8+sum(int(line.split()[-1])*2 for line in d['scripts'])+4
    check(len(d['scripts'])==45 and d['can_shift']==44 and {s.split()[0] for s in d['scripts'] if ' - ' in s}=={'13200621'},'scope coverage')
    print('45 baselines, 44 shifts, negative tests',d['negative_cases'],flush=True)
    (tmp/'syntax.lua').write_text(r'''for _,n in ipairs(arg)do local f=assert(io.open(n,"rb"));local s=f:read("*a"):gsub("^\239\187\191","");f:close();assert(load(s,n,"t",{})) end print(#arg)''')
    d['parsed']=run(tmp,['lua','syntax.lua',*sorted(p.name for p in tmp.glob('*-*.lua') if p.name!='test-host.lua')])
    check(int(d['parsed'])==90,'syntax')
    for t in ('test556','test560'):
        d[t]=run(tmp,['lua',src/(t+'.lua'),src/'Reviewed560.lua']);print(d[t])
    d['plugin_disabled']=run(tmp,['lua',src/'test560.lua',src/'Reviewed560.lua','off'])
    print('off',d['plugin_disabled'])
    check(d['plugin_disabled']==d['test560'],'plugin disabled coverage')
    d['matrix']=run(tmp,['lua',src/'lab_matrix.lua']).strip()
    check(d['matrix']=='mock state matrix passed 576','mock coverage')
    report=out/('matrix-'+tmp.name[-12:]+'.csv')
    shutil.copyfile(tmp/'matrix.csv',report)
    d['matrix_file']=report.name
    d['matrix_lua']=sha(src/'lab_matrix.lua')
    print(d['matrix'])
    d['generated']={x.stem[6:]:hashlib.md5(x.read_bytes()).hexdigest() for x in tmp.glob("after-*.lua")}
    d["locale"]=run(tmp,['lua',src/'locale_model.lua']).strip()
    check('192' in d["locale"],'locale')
    print(d['locale'])
