-- Input is the rendered line. Do not touch tooltip data, spell records or links.
local cn554suffix={
    ["野熊之"]="野熊之", ["of the Bear"]="野熊之",
    ["猛虎之"]="猛虎之", ["雄鹰之"]="雄鹰之", ["灵猴之"]="灵猴之",
    ["野狼之"]="野狼之", ["夜枭之"]="夜枭之", ["野猪之"]="野猪之",
    ["巨鲸之"]="巨鲸之", ["猎鹰之"]="猎鹰之", ["猩猩之"]="猩猩之"
}
local function cn554Line(data,line,x)
    if #x>600 or #x<8 then return x end
    local isItem=data.type==Enum.TooltipDataType.Item
    if isItem then
        if not cn8Public(data.id) or type(data.id)~="number" or
           not (line.type==Enum.TooltipDataLineType.ItemName or (data.lines and data.lines[1]==line)) then return x end
    elseif not x:find("Reduces the cooldown of Shield Slam by",1,true) then return x end
    local a,b,c=cn51Parts(x)
    if not b then a,b,c="",x,"" end
    if b:find("|",1,true) then return x end
    if isItem then
        local base,tail=b:match("^(.+)%s+(of the Bear)$")
        if not base then base,tail=b:match("^(.+)%s+(%S+之)$") end
        local suffix=tail and cn554suffix[tail]
        if not suffix then return x end
        local zh=cn51Exact("item",data.id,base)
        if zh==base or zh=="" then return x end
        return a..suffix..zh..c
    end
    -- The talent pane may supply a talent ID instead of a spell ID.
    -- Match the complete sentence only. Keep all values exactly as rendered.
    local t=b:gsub("%s+"," "):gsub(" sec, and "," sec., and "):gsub(" sec%. and "," sec., and ")
    local cd,chance,window=t:match("^Reduces the cooldown of Shield Slam by ([%d%.]+) sec%., and using this ability will also grant you an extra ([%d%.]+)%% chance to block the next attack within ([%d%.]+) sec%.$")
    if not cd then return x end
    for _,v in ipairs({cd,chance,window}) do
        if #v>12 or not (v:match("^%d+$") or v:match("^%d+%.%d+$")) then return x end
    end
    return a.."盾牌猛击的冷却时间缩短"..cd.."秒。使用盾牌猛击后，在"..window.."秒内格挡下一次攻击的几率额外提高"..chance.."%。"..c
end
