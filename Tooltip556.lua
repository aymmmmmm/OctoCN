-- Input is the rendered line. Do not touch tooltip data, spell records or links.
local cn556suffix={
    ["野熊之"]="野熊之", ["of the Bear"]="野熊之",
    ["of the Tiger"]="猛虎之", ["of the Eagle"]="雄鹰之", ["of the Monkey"]="灵猴之",
    ["of the Wolf"]="野狼之", ["of the Owl"]="夜枭之", ["of the Boar"]="野猪之",
    ["of the Whale"]="巨鲸之", ["of the Falcon"]="猎鹰之", ["of the Gorilla"]="猩猩之",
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
        if types:byte(i)==73 then
            if #v>512 or not v:match("^|T[^|%c]+|t$") then return end
        elseif types:byte(i)==65 then
            if #v>128 or v:find("[%c|]") then return end
        elseif types:byte(i)==85 then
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
-- A random suffix belongs to an exact item entry. Keep chat arguments and
-- tooltip body lines out of this helper.
local function cn560ItemName(id,b)
    if not cn8Public(id) or not cn8Public(b) or not cn52valid(id) or id<=0 or
       type(b)~="string" or #b>512 or b:find("[|%c]") then return b end
    local base,tail=b:match("^(.+)%s+(of the %a+)$")
    if not base then base,tail=b:match("^(.+)%s+(%S+之)$") end
    local suffix=tail and cn556suffix[tail]
    if not suffix then return b end
    local zh=cn51Exact("item",id,base)
    if zh==base or zh=="" or zh:find("[|%c]") then return b end
    return suffix..zh
end
local function cn556ById(data,line,x)
    if #x>3072 or #x<2 or not cn8Public(data.id) or type(data.id)~="number" then return x end
    local id,kind=data.id,data.type
    if id<=0 or id>4294967295 or id%1~=0 then return x end
    local enum=Enum.TooltipDataType
    if data.lines and data.lines[1]==line and (kind==enum.Spell or kind==enum.Unit or kind==enum.Object) then
        local key=kind==enum.Spell and "spell" or kind==enum.Unit and "npc" or "object"
        local a,b,c=cn51Parts(x)
        local label=cn560Review(key,id,b or x)
        if label~=(b or x) then return (a or "")..label..(c or "") end
    end
    local isItem=kind==enum.Item
    if isItem and not (line.type==Enum.TooltipDataLineType.ItemName or (data.lines and data.lines[1]==line)) then return x end
    local a,b,c=cn51Parts(x)
    if not b then a,b,c="",x,"" end
    if b:find("|",1,true) then
        if isItem then return x end
        b=b:gsub("|c%x%x%x%x%x%x%x%x([%d.,]+%%?)|r","%1")
        if b:find("|",1,true) and (not (kind==enum.Spell or (enum.UnitAura and kind==enum.UnitAura)) or b:find("|[HhKk]")) then return x end
    end
    if isItem then
        return a..cn560ItemName(id,b)..c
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

-- Talent panels can render provider text with AddLine, without any tooltipData.id.
-- Narrow the search by exact title, then require an unambiguous full rule match.
local function cn558Title(x)
    if not cn8Public(x) or type(x)~="string" or #x>256 then return end
    local _,title=cn51Parts(x)
    return cn558names[title or x]
end
local function cn558Describe(nodes,x)
    if not nodes or not cn8Public(x) or type(x)~="string" or #x>3072 or not x:find("[a-zA-Z]") then return x end
    local prefix,body,suffix=cn51Parts(x)
    if not body then prefix,body,suffix="",x,"" end
    if body:find("|",1,true) then
        -- Inline colors on amounts are presentation only. Never strip links or textures.
        body=body:gsub("|c%x%x%x%x%x%x%x%x([%d.,]+%%?)|r","%1")
        if body:find("|",1,true) then return x end
    end
    local t=body:gsub("\194\160"," "):gsub("%s+"," "):gsub("^ ",""):gsub(" $","")
    t=t:gsub(" sec%.,"," sec,"):gsub(" sec%. and "," sec, and "):gsub(" sec%.%."," sec.")
    local original=t
    t=t:gsub("(%d) seconds?%f[%A]","%1 sec"):gsub("(%d) secs%f[%A]","%1 sec")
    local chosen
    for i=1,#nodes do
        local bucket=cn556byid[-nodes[i]]
        for j=1,bucket and #bucket or 0 do
            local found=cn556render(cn556rules[bucket[j]],original) or (original~=t and cn556render(cn556rules[bucket[j]],t))
            if found then
                if chosen and chosen~=found then return x end
                chosen=found
            end
        end
    end
    return chosen and prefix..chosen..suffix or x
end
local function cn556Line(data,line,x,frame)
    local y=cn556ById(data,line,x)
    if y~=x then return y end
    local info=frame and frame.processingInfo
    local getter=info and info.getterName
    local enum=Enum.TooltipDataType
    if not cn8Public(getter) or not cn8Public(data.id) then return x end
    if getter~="GetTalent" and getter~="GetTraitEntry" and
       not (enum.Talent and data.type==enum.Talent) and not (enum.TraitEntry and data.type==enum.TraitEntry) then return x end
    local first=data.lines and data.lines[1]
    if not first or first==line or not cn8Public(first.leftText) then return x end
    return cn558Describe(cn558Title(first.leftText),x)
end
do
    -- Only the standard tooltip's visible font strings. Never replace a getter,
    -- override a talent provider, or cache live ranks/values between hovers.
    local attached=false
    local function draw(tip,onlyLast)
        if not tip or (tip.IsForbidden and tip:IsForbidden()) then return end
        local head=_G.GameTooltipTextLeft1
        if not head or not head.GetText then return end
        local nodes=cn558Title(head:GetText())
        if not nodes then return end
        local n=tip:NumLines()
        if not cn8Public(n) or type(n)~="number" or n<2 or n>64 then return end
        for i=onlyLast and n or 2,n do
            local f=_G["GameTooltipTextLeft"..i]
            if f and f.GetText and f.SetText and not (f.IsForbidden and f:IsForbidden()) then
                local raw=f:GetText()
                if cn8Public(raw) and type(raw)=="string" then
                    local translated=cn558Describe(nodes,raw)
                    if translated~=raw then f:SetText(translated) end
                end
            end
        end
    end
    local function attach()
        local tip=_G.GameTooltip
        if attached or not tip or not tip.NumLines then return end
        attached=true
        if tip.HookScript then tip:HookScript("OnShow",function(t) pcall(draw,t,false) end) end
        if tip.AddDoubleLine and type(hooksecurefunc)=="function" then
            hooksecurefunc(tip,"AddDoubleLine",function(t,x)
                if t==tip and cn8Public(x) and type(x)=="string" and #x>=4 and x:find("[a-zA-Z]") then
                    pcall(draw,t,true)
                end
            end)
        end
        if tip.AddLine and type(hooksecurefunc)=="function" then
            hooksecurefunc(tip,"AddLine",function(t,x)
                if t==tip and cn8Public(x) and type(x)=="string" and #x>=4 and x:find("[a-zA-Z]") then
                    pcall(draw,t,true)
                end
            end)
        end
    end
    if type(CreateFrame)=="function" then
        if _G.GameTooltip then pcall(attach) end
        if not attached then
            local listener=CreateFrame("Frame")
            listener:RegisterEvent("PLAYER_LOGIN")
            listener:SetScript("OnEvent",function(self) self:UnregisterEvent("PLAYER_LOGIN");pcall(attach) end)
        end
    end
end
