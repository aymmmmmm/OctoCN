Enum={TooltipDataType={Item=0,Spell=1,Unit=2,Object=3,Talent=4},TooltipDataLineType={ItemName=7}}
local tip=dofile("test-host.lua")
local n=0
local function check(kind,id,x,expected,body)
    local line={type=body and 0 or 7}
    local data={id=id,type=kind,lines={body and {} or line}}
    local y=tip({processingInfo={tooltipData=data}},line,x)
    assert(y==(expected or x),tostring(y))
    n=n+1
end
check(0,4562,"Severing Axe 野熊之","野熊之斩首之斧")
check(0,4562,"Severing Axe of the Bear","野熊之斩首之斧")
check(0,4562,"|cff00ff00Severing Axe 野熊之|r","|cff00ff00野熊之斩首之斧|r")
check(0,4562,"Severing Axe","斩首之斧")
check(0,4563,"Severing Axe 野熊之")
check(0,4562,"Severing Axe 测试之")
check(0,4562,"Severing Axe 野熊之",nil,true)
check(0,4562,"野熊之斩首之斧")
for k,v in pairs({Tiger="猛虎",Eagle="雄鹰",Monkey="灵猴",Wolf="野狼",Owl="夜枭",Boar="野猪",Whale="巨鲸",Falcon="猎鹰",Gorilla="猩猩"}) do
    check(0,4562,"Severing Axe of the "..k,v.."之斩首之斧")
end
check(0,4562,"Severing Axe of the Unknown")
local function test(k,id,c,p,w)
    local x="Reduces the cooldown of Shield Slam by "..c.." sec., and using this ability will also grant you an extra "..p.."% chance to block the next attack within "..w.." sec."
    local y="盾牌猛击的冷却时间减少"..c.."秒，使用盾牌猛击会使你有"..p.."%几率在"..w.."秒内格挡下一次攻击。"
    check(k,id,x,y,true)
    check(k,id,x:gsub("extra ([%d.]+%%)","extra |cffff9900%1|r"),y,true)
    check(k,id,x:gsub("extra ([%d.]+%%)","extra |Htest|h%1|h"),nil,true)
    check(k,id,x:gsub("sec%.,","sec,"),y,true)
    check(k,id,x:gsub("sec%.,","sec."),y,true)
    check(k,id,x..' extra',nil,true)
    check(k,id,x:gsub("Shield Slam","Shield Block"),nil,true)
    check(k,id,x:gsub("grant you","grant\nyou"),y,true)
    check(k,id,"|cffffff00"..x.."|r","|cffffff00"..y.."|r",true)
end
test(1,51598,"0.75","35","4.5")
test(4,88,"1.5","70","9")
test(1,51599,"1.25","37.5","6.25")
issecretvalue=function(x) return x=="Severing Axe 野熊之" end
check(0,4562,"Severing Axe 野熊之")
print("tooltip cases passed "..n)
