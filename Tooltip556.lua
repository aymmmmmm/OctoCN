-- Input is the rendered line. Do not touch tooltip data, spell records or links.
local cn556suffix={
    ["野熊之"]="野熊之", ["of the Bear"]="野熊之",
    ["猛虎之"]="猛虎之", ["雄鹰之"]="雄鹰之", ["灵猴之"]="灵猴之",
    ["野狼之"]="野狼之", ["夜枭之"]="夜枭之", ["野猪之"]="野猪之",
    ["巨鲸之"]="巨鲸之", ["猎鹰之"]="猎鹰之", ["猩猩之"]="猩猩之"
}
local cn556units={sec="秒",secs="秒",second="秒",seconds="秒",min="分钟",mins="分钟",minute="分钟",minutes="分钟",hr="小时",hrs="小时",hour="小时",hours="小时",day="天",days="天"}
local function cn556render(rule,t)
    local a={t:match(rule[1])}
    if not a[1] then return end
    local types=rule[2]
    if types=="" then return rule[3] end
    if #a~=#types then return end
    for i=1,#types do
        local v=a[i]
        if types:byte(i)==85 then
            local unit=cn556units[v]
            if not unit then return end
            a[i-1]=a[i-1]..unit
        else
            if #v>24 then return end
            local plain=v:gsub(",","")
            if not (plain:match("^%d+$") or plain:match("^%d+%.%d+$")) then return end
            if v:find(",",1,true) then
                local int=v:match("^(%d[%d,]*)")
                if not int or not int:match("^%d%d?%d?,") or int:gsub("^%d%d?%d?,",","):gsub(",%d%d%d","")~="" or v:find("%..*,") then return end
            end
        end
    end
    return (rule[3]:gsub("\001(%d+)\002",function(i) return a[tonumber(i)] end))
end
local function cn556Line(data,line,x)
    if #x>3072 or #x<2 or not cn8Public(data.id) or type(data.id)~="number" then return x end
    local id,kind=data.id,data.type
    if id<=0 or id>4294967295 or id%1~=0 then return x end
    local enum=Enum.TooltipDataType
    local isItem=kind==enum.Item
    if isItem and not (line.type==Enum.TooltipDataLineType.ItemName or (data.lines and data.lines[1]==line)) then return x end
    local a,b,c=cn51Parts(x)
    if not b then a,b,c="",x,"" end
    if b:find("|",1,true) then return x end
    if isItem then
        local base,tail=b:match("^(.+)%s+(of the Bear)$")
        if not base then base,tail=b:match("^(.+)%s+(%S+之)$") end
        local suffix=tail and cn556suffix[tail]
        if not suffix then return x end
        local zh=cn51Exact("item",data.id,base)
        if zh==base or zh=="" then return x end
        return a..suffix..zh..c
    end
    if kind==enum.Unit or kind==enum.Object or kind==enum.Currency then return x end
    local talent=(enum.Talent and kind==enum.Talent) or (enum.TraitEntry and kind==enum.TraitEntry)
    local spell=kind==enum.Spell or (enum.UnitAura and kind==enum.UnitAura)
    local bucket
    if enum.UnitAura and kind==enum.UnitAura then bucket=cn556byid[4294967296+id]
    elseif (talent or spell) and id>9200000 and id<9300000 then bucket=cn556byid[9200000-id]
    elseif talent then bucket=cn556byid[-id] or cn556byid[id]
    elseif spell then bucket=cn556byid[id]
    else return x end
    if not bucket or not b:find("[a-zA-Z]") then return x end
    if spell and data.lines and data.lines[1]==line then return x end
    local t=b:gsub("\194\160"," "):gsub("%s+"," "):gsub("^ ",""):gsub(" $",""):gsub(" sec%.,"," sec,"):gsub(" sec%. and "," sec, and "):gsub(" sec%.%."," sec.")
    local chosen
    for i=1,#bucket do
        local found=cn556render(cn556rules[bucket[i]],t)
        if found then
            if chosen and chosen~=found then return x end
            chosen=found
        end
    end
    if chosen then return a..chosen..c end
    return x
end
