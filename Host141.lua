-- Execute only the extracted UI script and two dependent statements.
-- No game, network, shell, Lua file APIs or host globals are exposed to it.
local loadChunk=loadstring or load
local function invoke(source,name,env)
    local f,e
    if setfenv then
        f,e=loadChunk(source,name)
        if f then setfenv(f,env) end
    else
        f,e=load(source,name,"t",env)
    end
    assert(f,e)
    return f()
end
local function environment(locale)
    local function nop() end
    local function frame()
        return {SetForbidden=nop,SetScript=nop,RegisterEvent=nop,UnregisterEvent=nop,
            RegisterUnitEvent=nop,Hide=nop,Show=nop,HookScript=nop}
    end
    local env={
        CreateFrame=frame,C_RestrictedActions={CheckAllowProtectedFunctions=function() return true end},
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
local function test(source,name,locale,game,private)
    local env=environment(locale)
    local original=env.GetLocale
    invoke(source,name,env)
    assert(type(env.TooltipDataHandlerMixin)=="table")
    assert(type(env.AddTooltipDataAccessor)=="function")
    invoke(game,"GameTooltip.lua:951",env)
    invoke(private,"PrivateAurasTooltip.lua:1",env)
    assert(type(env.GameTooltipDataMixin.SetUnitPrivateAura)=="function")
    local stub={ProcessInfo=function(_,info)return info end}
    local got=env.GameTooltipDataMixin.SetUnitPrivateAura(stub,"target",321)
    assert(got.getterName=="GetUnitPrivateAura" and got.getterArgs[1]=="target" and got.getterArgs[2]==321)
    assert(original==env.GetLocale and env.GetLocale()==locale)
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
print(test(read(arg[1]),arg[1],arg[2],read("game.lua"),read("private.lua")))
