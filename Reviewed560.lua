-- Display-only translations. Require the same route, ID and full source.
local cn560Pairs={
    npc={
        [62081]={"Jerry Gallywix","杰里·加里维克斯"},
        [2510020]={"BBPR Pollster","BBPR民意调查员"},
    },
    object={
        [173221]={"Horde Mailbox","部落邮箱"},
        [180797]={"PX-238 Winter Wondervolt TRAP","PX-238冬幕欢乐制造器陷阱"},
    },
    objective={
        [8078]={"Bring Jin'rokh the Breaker a Primal Hakkari Girdle.  You must also have a reputation equal to or greater than Honored with the Zandalar Tribe.$B$BJin'rokh the Breaker is located on Yojamba Isle, Stranglethorn Vale.","把一条原始哈卡莱束带交给击碎者金罗克。你在赞达拉部族的声望必须达到尊敬或更高。$B$B击碎者金罗克在荆棘谷的尤亚姆巴岛上。"},
        [8079]={"Bring Jin'rokh the Breaker a Primal Hakkari Kossack.  You must also have a reputation equal to or greater than Revered with the Zandalar Tribe.$B$BJin'rokh the Breaker is located on Yojamba Isle, Stranglethorn Vale.","把一条原始哈卡莱套索交给击碎者金罗克。你在赞达拉部族的声望必须达到崇敬或更高。$B$B击碎者金罗克在荆棘谷的尤亚姆巴岛上。"},
    },
    progress={
        [578]={"Locate the haunted island","找到闹鬼的岛屿"},
        [41110]={"Win a battle in Blood Ring","在血环中赢得一场战斗"},
        [41802]={"Explored the Tomb's depths","已探索先祖之墓深处"},
    },
    spell={
        [12284]={"[Deprecated] Mace Specialization","[已废弃] 锤类武器专精"},
        [14909]={"[Deprecated] Searing Light","[已废弃] 灼热之光"},
        [18694]={"[Deprecated] Improved Imp","[已废弃] 强化小鬼"},
        [19596]={"[Deprecated] Bestial Swiftness","[已废弃] 野兽迅捷"},
        [20905]={"[Deprecated] Trueshot Aura","[已废弃] 强击光环"},
        [20906]={"[Deprecated] Trueshot Aura","[已废弃] 强击光环"},
    },
    story={
        [1116]={"Getting the information on Nazz is quite a favor, $n.  Yes, quite a favor.  But you've come all the way from the Shimmering Flats to get it... are you willing to travel some more?$B$BWhile I contact my sources, why don't you gather something for me, eh?$B$BHm... what will it be?  How about dream dust, from the dragon whelps of the Swamp of Sorrows.  Yes, I'd love some dream dust for my snuff pouch!$B$BGet it for me, $n, and I'll give you the information you seek.","要弄到纳兹的情报，可得欠我一个大人情，$n。没错，天大的人情。你从闪光平原一路赶来打听这件事……愿不愿意再跑一趟？$B$B趁我联络线人的工夫，你去帮我收集点东西，怎么样？$B$B嗯……要什么好呢？悲伤沼泽的雏龙身上有梦境之尘，就要那个吧。我正想在鼻烟袋里放点梦境之尘呢！$B$B把东西带回来，$n，我就把你要的情报告诉你。"},
        [8201]={"It is true.  Hakkar now dwells in Zul'Gurub, bathing in the power of our gods.  Enthralled high priests now channel the energies of our most sacred divinities into the Soulflayer, who will soon have a strength beyond any being of Azeroth.  He must be stopped!$B$BTake this sacred cord, and string through it the heads of the high priests responsible for channeling our gods' energy.$B$BWhen you have done this, return to me.","千真万确。哈卡如今就在祖尔格拉布，沐浴在我们诸神的力量之中。那些受他奴役的高阶祭司正把我们最神圣的神灵之力源源不断地输给噬灵者。很快，他的力量就会凌驾于艾泽拉斯的一切生灵之上。必须阻止他！$B$B拿着这根神圣之索，把那些给他输送神力的高阶祭司的头颅串在一起。$B$B办好之后就回来找我。"},
        [55025]={"I'm losing my mind down here. We've been told to stay a bit under the roof for a while after the old Brightwater took a few cannonballs to the side.$B$BBeen forced to stay in refuge for a few days now and I'm going loopy! Aaah, if only there was a way to get some booze... Wait a second, you can get booze.$B$BSince we can't, make a trip up to The Salty Sailor and get me the following... Ahem...$B$B5 Jugs of Bourbon\0103 Flagons of Mead\01010 Flasks of Port\010...and 10 Cherry Grogs!","我待在这下面都快疯了。老亮水号的船舷挨了几发炮弹，上头就让我们躲在屋里避避风头。$B$B在这里躲了好几天，我都快憋坏了！唉，要是能弄点酒来就好了……等等，你能弄到酒啊！$B$B我们出不去，你就去水手之家旅店，帮我带点东西回来……咳咳……$B$B5瓶麦芽酒\0103瓶壶装蜜酒\01010瓶波尔多酒\010……还有10瓶樱桃酒！"},
    },
}
local function cn560Review(kind,id,x)
    if not cn8Public(kind) or not cn8Public(id) or not cn8Public(x) or type(kind)~="string"
        or not cn52valid(id) or type(x)~="string" then return x end
    local pair=cn560Pairs[kind] and cn560Pairs[kind][id]
    if not pair or #x>4096 or x:find("[%z\001\002]") then return x end
    if kind=="progress" then
        local a,t,c=x:match("^(%s*%d+%s*/%s*%d+%s+)(.+)(%s*)$")
        if not t then a,t,c=x:match("^(%s*)(.-)(:%s*%d+%s*/%s*%d+%s*)$") end
        local before,body,after=cn51Parts(t or x)
        if (body or t or x)==pair[1] then return (a or "")..(before or "")..pair[2]..(after or "")..(c or "") end
        return x
    end
    if kind~="story" and kind~="objective" then return x==pair[1] and pair[2] or x end
    if x:find("|",1,true) then return x end
    local body=x:gsub("\r\n","\n"):gsub("%$[Bb]","\n")
    local src=pair[1]:gsub("%$B","\n")
    local dst=pair[2]:gsub("%$B","\n")
    if src==body then return dst end
    -- Quest 1116 interpolates the same player name twice. Only a literal
    -- match of the complete expanded message can reuse the translation.
    if id==1116 and kind=="story" then
        local at=src:find("$n",1,true)
        local length=(#body-#src+4)/2
        if length<1 or length>64 or length%1~=0 then return x end
        local name=body:sub(at,at+length-1)
        if name:find("[|<>%c%%%$%s]") then return x end
        if src:gsub("%$n",function()return name end)==body then
            return (dst:gsub("%$n",function()return name end))
        end
    end
    return x
end
