-- The loaded host and the four real provider blocks come from LabText570.
-- Only the call sites and the carrier prefixes below are synthetic.
local suite = assert(loadfile(arg[1], "t", setmetatable({arg=false},{__index=_G})))()
local function read(path)
    local f=assert(io.open(path,"rb"))
    local text=f:read("*a")
    f:close()
    return text
end
local game="GameTooltipDataMixin=CreateFromMixins(TooltipDataHandlerMixin)"
local private='GameTooltipDataMixin.SetUnitPrivateAura=AddTooltipDataAccessor("GetUnitPrivateAura")'
local runs=0
for _,locale in ipairs({"enUS","zhCN"}) do
    for _,case in ipairs({"original","absent","dropped","failed","translated","no-plugin","global"}) do
        local source=read(case=="original" and "host-stock.lua" or "host.lua")
        local prefix=case=="no-plugin" and "off" or "part"
        local function part(n)return read(prefix..n..".lua") end
        local result=suite(source,"synthetic",locale,game,private,case,part(0),part(1),
            "TooltipUtil={}\n"..part(2),"TooltipComparisonManager={}\n"..part(3))
        assert(result:match("missing dependency reproduced"))
        runs=runs+1
    end
end
print("synthetic host cases passed "..runs)
