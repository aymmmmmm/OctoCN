"""Separate production and 5.6.4 builds on the same pristine isolated input."""
from lab_tools import *
from lab_evidence import rows
get=lambda p:json.loads(p.read_bytes())
old=Path(os.environ['OLD564'])
release=next(get(p) for p in out.glob('run-release-*.json') if get(p)['passed'])
with stage('identity') as (tmp,m):
    template=(src/'LabScripts.cs').read_text('utf8')
    dr=tmp/'Proof.cs'
    dr.write_text(template[:template.index('            var keys=')]+'''
            var ids=new[]{LoginFile,5613055};
            var keys=EnglishKeys(s.ReadManifest("root"),new HashSet<int>(ids));
            var enc=CascStoreReader.ParseEncodingCKeys(s.ReadManifest("encoding"),new HashSet<string>(keys.Values.Select(CascHash.Hex)));
            foreach(var id in ids){
                var ck=keys[id];
'''+template[template.index("                byte[] raw"):template.index('                string body=')]+'''
                if(id==LoginFile)File.WriteAllBytes("login.lua",TranslateLogin(raw));
                else {
                    var patch=LuaPatcher.Apply(native.UiScripts.Single(u=>u.IsHost),raw);
                    var before=LuaPatcher.Tooltip556(patch.PatchedUtf8);
                    File.WriteAllBytes("provider.lua",before);
                    File.WriteAllBytes("stock.lua",raw);
                }
            }
        }
    }
}''',encoding='utf8')
    outputs={}
    for key,root,folder in [('564',src.parent/'OctoCN-5.6.4',old),('565',src,out)]:
        sub=tmp/key
        sub.mkdir()
        (sub/'.owner').write_text(key)
        d=m[key]={}
        exe=build(sub,d,dr,source=root)
        run(sub,[exe,fixture()])
        plan=next(folder.glob('txn-zhCN-*-1-zhCN.txt'))
        login=(sub/'login.lua').read_bytes()
        provider=(sub/'provider.lua').read_bytes()
        outputs[key]=(login,provider)
        check(all(rows(plan,k)['5612756'][1]==hashlib.md5(login).hexdigest() for k in ['','EN|']),'login byte identity')
        if key=='564':
            check(rows(plan)['5613055'][1]==hashlib.md5(provider).hexdigest(),'previous full script reference')
        else:
            check(release['code']==d['code'],'current compiler inputs')
        d['login_size']=len(login)
        d['provider']=hashlib.sha256(provider).hexdigest()
        run(sub,['lua','-e',"assert(loadfile('login.lua'))"])
    a,b=outputs['564'],outputs['565']
    check(a[1]==b[1],'pre-split provider changed')
    check(a[0].replace(b'\r\n',b'\n')==b[0].replace(b'\r\n',b'\n') and len(a[0])-len(b[0])==21,'unexpected login change')
    m['removedCR']=21
    m['beforeSplitBytes']=len(a[1])
    m['loginNormalized']=hashlib.sha256(a[0].replace(b'\r\n',b'\n')).hexdigest()
    print(m['loginNormalized'],m['beforeSplitBytes'],m['removedCR'])
