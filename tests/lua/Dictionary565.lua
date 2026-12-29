-- Offline, in-memory instrumentation of the unmodified provider and the four
-- suffixes from the actual candidate. No code here is bundled in the installer.
local function read(name)
    local f=assert(io.open(name,"rb"))
    local s=f:read("*a")
    f:close()
    return s
end
local function loadProvider(name)
    local env={GetLocale=function()return "enUS" end}
    env._G=env
    for _,key in ipairs({"pcall","tostring","tonumber","error","table","setmetatable","math","string","type","next","ipairs","pairs","select","rawget","rawset"})do env[key]=_G[key] end
    local function run(file)
        local s,n=read(file):gsub("\nlocal function cn8Public%(x%)",[[

snapshot={cn52data,cn52names,cn52setIndex,cn52sets,cn52goals,cn52multi,cn52prior,cn52progress,cn52story}
local function cn8Public(x)]])
        assert(n==((file==name or file=="part3.lua") and 1 or 0))
        assert(load(s,file,"t",env))("Blizzard_SharedXMLGame",env)
    end
    if name then run(name) else for i=0,3 do run("part"..i..".lua") end end
    assert(type(env.OctoCN52Lookup)=="function" and #env.snapshot==9)
    return env
end
local prev,now=loadProvider("previous.lua"),loadProvider()
local entries,bytes,tests,translated=0,0,0,0
local function compare(a,b)
    assert(type(a)==type(b))
    if type(a)=="table" then
        for k,v in pairs(a) do compare(v,b[k]) end
        for k in pairs(b) do assert(a[k]~=nil) end
    else
        entries=entries+1
        if type(a)=="string" then bytes=bytes+#a end
        assert(a==b)
    end
end
compare(prev.snapshot,now.snapshot)
local same,other,kept=0,0,0
local overrides={}
local text=read("previous.lua")
for id,original,zh in text:gmatch('if q==(%d+) and x=="(.-)" then return "(.-)" end')do
    overrides[tonumber(id).."|"..original]=zh
end
local matched=0
local special={}
for kind,pool in pairs(prev.snapshot[1]) do
    local n=0
    for block,list in pairs(pool) do
        for offset,english,chinese in list:gmatch("\001(%d+)\002([^\001\002]*)\002([^\001]*)") do
            local id=block*32+tonumber(offset)
            local a=prev.OctoCN52Lookup(kind,id,english)
            local b=now.OctoCN52Lookup(kind,id,english)
            assert(a==b,kind.." "..id)
            if b==chinese and english~=chinese then translated=translated+1
            elseif b==chinese then same=same+1
            elseif b==english then kept=kept+1
            else
                other=other+1
                if kind=="objective" and overrides[id.."|"..english]==b then matched=matched+1 end
                special[kind]=(special[kind] or 0)+1
            end
            n=n+1
        end
    end
    tests=tests+n
    print(kind,n)
end
for k,v in pairs(special)do print("alternate",k,v) end
print("totals",entries,bytes,tests,translated,same,other,kept,matched)
assert(tests>100000 and translated>100000)
