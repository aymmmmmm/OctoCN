"""Exercise each individual unrecognized/missing attachment point, without editing a client."""
from lab_tools import *
with stage('spare-site') as (tmp,m):
    s=(src/'LabScripts.cs').read_text('utf8').replace("TipSites.Take(4)","TipSites.Take(5)")
    s=s[:s.index("                    var parts=TipParts")]+r'''
                    for(int j=0;j<5;j++)File.WriteAllBytes("site"+j+".lua",carriers[j]);
                    for(int j=0;j<4;j++){
                        var chosen=carriers.Where((v,k)=>k!=j).ToArray();
                        var v565=TipParts(raw,improved,chosen);
                        Need(v565!=null && v565[4].Length<22000,"alternate");
                        File.WriteAllBytes("host.lua",v565[4]);
                        for(int n=0;n<4;n++){
                            Need(v565[n].Take(chosen[n].Length).SequenceEqual(chosen[n]),"prefix");
                            if(j==0)File.WriteAllBytes("suffix"+n+".lua",v565[n].Skip(chosen[n].Length).ToArray());
                            Need(File.ReadAllBytes("suffix"+n+".lua").SequenceEqual(v565[n].Skip(chosen[n].Length)),"suffix");
                        }
                    }
                    return;
                }
            }
        }
    }
}'''
    driver=tmp/'spare.cs'
    driver.write_text(s,encoding='utf8')
    run(tmp,[build(tmp,m,driver),fixture()])
    logic=(src/'Host141.lua').read_text('utf8').split('local function test(')[0]
    (tmp/'spare.lua').write_text(logic+r'''
local function read(file)
    local f=assert(io.open(file..".lua","rb"));local text=f:read("*a");f:close();return text
end
for i=0,3 do
    for _,locale in ipairs({"enUS","zhCN"})do
        for _,detached in ipairs({false,true})do
            local env,ns=environment(locale),{}
            if detached then ns=nil end
            local index=0
            for n=0,4 do
                if n==3 then
                    invoke(read("host"),"native",env,ns)
                    assert(type(env.TooltipDataHandlerMixin)=="table" and type(env.AddTooltipDataAccessor)=="function")
                    assert((ns or env).OctoCN565Tip==nil)
                end
                local source=read("site"..n)
                if i~=n then source=source..read("suffix"..index);index=index+1 end
                invoke(source,"attachment"..n,env,ns)
            end
            assert(type(env.StaticModelInfo)=="table" and type(env.TooltipComparisonManager)=="table")
            assert(type((ns or env).OctoCN565Tip)=="function" and type(env.OctoCN52Lookup)=="function")
            assert(env.GetLocale()==locale)
            print("pass",i,locale,detached)
        end
    end
end
''',encoding='utf8')
    m['test']=sha(tmp/'spare.lua')
    m['passed_cases']=run(tmp,['lua','spare.lua']).splitlines()
    check(len(m['passed_cases'])==16,'alternate sites')
    print(len(m['passed_cases']),'alternate site cases')
