-- Execute only the extracted UI script and two dependent statements.
-- No game, network, shell, Lua file APIs or host globals are exposed to it.
local loadChunk=loadstring or load
local function invoke(source,name,env,ns)
    local f,e
    if setfenv then
        f,e=loadChunk(source,name)
        if f then setfenv(f,env) end
    else
        f,e=load(source,name,"t",env)
    end
    assert(f,e)
    return f("Blizzard_SharedXMLGame",ns)
end
local function environment(locale)
    local function nop() end
    local function frame()
        return {SetForbidden=nop,SetScript=nop,RegisterEvent=nop,UnregisterEvent=nop,
            RegisterUnitEvent=nop,Hide=nop,Show=nop,HookScript=nop}
    end
    local env={
        SetupLocalization=nop,RegisterEventCallback=nop,CreateFrame=frame,C_RestrictedActions={CheckAllowProtectedFunctions=function() return true end},
        Enum={TooltipDataType={Item=0,Spell=1,Unit=2,Object=3,Talent=4},TooltipDataLineType={ItemName=7}},
        tInvert=function(t)local r={} for k,v in pairs(t) do r[v]=k end return r end,
        CreateSecureDelegate=function(f)return f end,
        CreateFromMixins=function(...)
            local result={}
            for i=1,select("#",...) do
                local data=select(i,...)
                assert(type(data)=="table","Usage: local object = CreateFromMixins(...)")
                for k,v in pairs(data) do result[k]=v end
            end
            return result
        end,
        GetLocale=function()return locale end,IsLoggedIn=function()return false end,
        issecure=function()return true end,
        GetTime=function()return 0 end, canaccessallvalues=function() return true end,
    }
    for _,k in ipairs({"assert","error","next","pairs","ipairs","unpack","rawget","rawset","setmetatable",
        "getmetatable","type","math","string","pcall","xpcall","table","select","tostring","tonumber"}) do env[k]=_G[k] end
    env._G=env
    return env
end
local function test(source,name,locale,game,private,case,s0,s1,s2,s3)
    local env=environment(locale)
    local original=env.GetLocale
    local ns=case=="global" and env or {}
    if case~="original" and case~="absent" then
        invoke(s0,"Shared/Localization",env,ns)
        if case~="dropped" then invoke(s1,"Mainline/Localization",env,ns) end
        invoke(s2,"TooltipUtil",env,ns)
    end
    invoke(source,name,env,ns)
    if case~="original" and case~="absent" then
        if case=="failed" then
            s3=assert((s3:gsub("local function cn8Public%(x%)","error('provider failure')\nlocal function cn8Public(x)",1)))
        end
        invoke(s3,"TooltipComparisonManager",env,ns)
        assert(type(env.TooltipComparisonManager)=="table" and type(env.TooltipUtil)=="table")
        assert(not ns.OctoCN565Data0 and not ns.OctoCN565Data1 and not ns.OctoCN565Data2)
    end
    local complete=case=="translated" or case=="no-plugin" or case=="global"
    assert((type(ns.OctoCN565Tip)=="function")==complete,case)
    if complete then assert(type(env.OctoCN52Lookup)=="function") end
    assert(type(env.TooltipDataHandlerMixin)=="table")
    assert(type(env.AddTooltipDataAccessor)=="function")
    invoke(game,"GameTooltip.lua:951",env)
    invoke(private,"PrivateAurasTooltip.lua:1",env)
    assert(type(env.GameTooltipDataMixin.SetUnitPrivateAura)=="function")
    local stub={ProcessInfo=function(_,info)return info end}
    local got=env.GameTooltipDataMixin.SetUnitPrivateAura(stub,"target",321)
    assert(got.getterName=="GetUnitPrivateAura" and got.getterArgs[1]=="target" and got.getterArgs[2]==321)
    assert(original==env.GetLocale and env.GetLocale()==locale)
    local last
    env.GameTooltip_AddColoredLine=function(_,text)last=text end
    local function line()
        last=nil
        env.GameTooltipDataMixin.AddLineDataText({}, {leftText="TEST"})
        return last
    end
    if not complete then assert(line()=="TEST") end
    if case~="original" then
        ns.OctoCN565Tip=function()error("translator error")end
        assert(line()=="TEST")
        ns.OctoCN565Tip=function()return false end
        assert(line()=="TEST")
        ns.OctoCN565Tip=function()return "测试" end
        assert(line()=="测试")
    end
    local missing=environment(locale)
    local ok,err=pcall(invoke,game,"GameTooltip.lua:951",missing)
    assert(not ok and err:find("CreateFromMixins",1,true))
    local good,reason=pcall(invoke,private,"PrivateAurasTooltip.lua:1",missing)
    assert(not good and reason:find("nil value",1,true))
    return "loaded | mixin | accessor | dispatch | locale | missing dependency reproduced"
end
if not arg then return test end
local function read(p)
    local f=assert(io.open(p,"rb"))
    local v=f:read("*a"):gsub("^\239\187\191","")
    f:close()
    return v
end
print(test(read(arg[1]),arg[1],arg[2],read("game.lua"),read("private.lua"),arg[3],read(arg[4]),read(arg[5]),read(arg[6]),read(arg[7])))
