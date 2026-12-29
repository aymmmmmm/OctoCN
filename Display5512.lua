-- This code runs inside the existing tooltip host, after its private lookup
-- tables are initialized. No writes to third-party files or saved variables.
do
    local pluginCompatibility=true -- OctoCN5512
    local original=cn52dispatch
    local function publicString(x)
        return cn8Public(x) and type(x)=="string" and #x<=1024 and not x:find("[%z\001\002]")
    end
    local function unwrap(s)
        local a,b,c=cn51Parts(s)
        if b then return a,b,c end
        return "",s,""
    end
    -- Keep whitespace belonging to a name. Separate the minimum UI prefix
    -- before considering verbs, color spans or formatting whitespace.
    local function prefixed(s)
        local a,x,c=s:match("^(|c%x%x%x%x%x%x%x%x)([^|]+)(|r)$")
        if not x then a,x,c="",s,"" end
        local p,b=x:match("^(%[%d+%+?%]%s?)(.+)$")
        if p then return a..p,b,c,"title" end
        p,b=x:match("^(%d+%s*/%s*%d+%s)(.+)$")
        if p then return a..p,b,c,"goal" end
    end
    local function split(s)
        local a,x,c=unwrap(s)
        local p,b=x:match("^(%[%d+%+?%]%s*)(.+)$")
        local role
        if p then role="title" else
            p,b=x:match("^(%d+%s*/%s*%d+%s+)(.+)$")
            if not p then p,b=x:match("^(|c%x%x%x%x%x%x%x%x%d+/%d+|r%s+)(.+)$") end
            if p then role="goal" end
        end
        if not p then p,b="",x end
        local l,t,r=unwrap(b)
        if role=="title" then
            if not t:find("|",1,true) then return a..p..l,t,r..c,role end
            return
        end
        -- A trailing counter can surround a colored label, or be colored
        -- separately. Strip this layer before recognizing the terminal verb.
        local bare,tail=t:match("^(.+)(:%s*%d+%s*/%s*%d+)$")
        if not bare then bare,tail=t:match("^(.+)(:%s*|c%x%x%x%x%x%x%x%x%d+%s*/%s*%d+|r)$") end
        if bare then
            local h,n,z=unwrap(bare)
            l=l..h;t=n;r=z..tail..r;role="goal"
        end
        local verb,unit=t:match("^(消灭%s*)(.+)$")
        if not verb then verb,unit=t:match("^(击杀%s*)(.+)$") end
        if not verb then verb,unit=t:match("^(Slay%s+)(.+)$") end
        if not verb then verb,unit=t:match("^(Kill%s+)(.+)$") end
        if verb then
            if verb:match("^%a") then verb="消灭" end
            l=l..verb;t=unit;role="npc"
        end
        local who=t:match("^(.+) slain$")
        if who and not verb then t=who;l=l.."消灭";role="npc" end
        if role=="npc" then
            local h,n,z=unwrap(t)
            l=l..h;t=n;r=z..r
        end
        if t:find("|",1,true) then return end
        return a..p..l,t,r..c,role
    end
    local function bareLabel(kind,id,text)
        local y=cn560Review(kind,id,text)
        if y~=text then return y end
        return original(kind,id,text)
    end
    local function render(kind,id,x)
        -- Reviewed full-source matches take precedence over permissive legacy
        -- quest patterns, including after the client interpolates a name.
        if not cn8Public(x) or not cn8Public(kind) or not cn8Public(id) then return x end
        local reviewed=cn560Review(kind,id,x)
        if reviewed~=x then return reviewed end
        local val=original(kind,id,x)
        if not cn8Public(val) then return val end
        if val~=x or not cn52valid(id) or id<=0 then return val end
        if not publicString(x) then return val end
        if kind~="title" and kind~="npc" and kind~="item" and kind~="object" and kind~="loot" then return val end
        local before,name,after,section=prefixed(x)
        if name and ((section=="title")==(kind=="title")) and not name:find("|",1,true) then
            local exact=bareLabel(kind,id,name)
            if exact~=name then return before..exact..after end
        end
        local a,t,b,role=split(x)
        if not role or (role=="title")~=(kind=="title") or (role=="npc" and kind~="npc") then return val end
        local y=bareLabel(kind,id,t)
        if y~=t then return a..y..b end
        return val
    end
    cn52dispatch=render
    OctoCN52Lookup=render

    -- Only touch display labels of typed links. No change to IDs, arguments,
    -- chat event routing, click targets, ordinary player text or author names.
    local linkKind={item="item",spell="spell",quest="title"}
    local function links(x)
        if not x:find("|H",1,true) then return x end
        return (x:gsub("()(|H(%a+):(%d+)([^|%c]*)|h%[)([^|%c%]]+)(%]|h)",function(start,head,k,id,rest,label,tail)
            local kind=linkKind[k]
            if not kind or #id>10 or (rest~="" and rest:sub(1,1)~=":") then return end
            local pos=start-1
            while pos>0 and x:byte(pos)==124 do pos=pos-1 end
            if (start-1-pos)%2~=0 then return end
            local key=tonumber(id)
            if not cn52valid(key) or key<=0 then return end
            local zh=render(kind,key,label)
            if kind=="item" and zh==label then zh=cn560ItemName(key,label) end
            if zh~=label and not zh:find("[|%c%]]") then return head..zh..tail end
        end))
    end
    local function system(s)
        local who,level,enemy,rank,zone=s:match("^A tragedy has occurred%. Hardcore character ([^|%c]+) %(level (%d+)%) has fallen to ([^|%c]+) %(level (%d+)%) in ([^|%c]+)%. May this sacrifice not be forgotten%.$")
        if who then
            return "噩耗！硬核角色"..who.."（"..level.."级）在"..zone.."被"..enemy.."（"..rank.."级）击杀。愿这份牺牲不被遗忘。"
        end
        return s
    end
    local function filter(_,event,msg,...)
        if not publicString(msg) or not cn8Public(event) then return false end
        local ok,out=pcall(links,msg)
        if not ok then return false end
        if event=="CHAT_MSG_SYSTEM" then out=system(out) end
        if out~=msg then return false,out,... end
        return false
    end
    local chatReady=false
    local function registerChat()
        local add=(ChatFrameUtil and ChatFrameUtil.AddMessageEventFilter) or ChatFrame_AddMessageEventFilter
        if chatReady or type(add)~="function" then return end
        chatReady=true
        for _,ev in ipairs({"SYSTEM","SAY","YELL","WHISPER","WHISPER_INFORM","GUILD","OFFICER","PARTY","PARTY_LEADER","RAID","RAID_LEADER","CHANNEL","INSTANCE_CHAT","INSTANCE_CHAT_LEADER","LOOT","RAID_WARNING","BN_WHISPER","BN_WHISPER_INFORM","COMMUNITIES_CHANNEL"}) do
            pcall(add,"CHAT_MSG_"..ev,filter)
        end
    end
    -- Restrict the fallback to quest/guide surfaces and exact unambiguous
    -- labels. Table IDs remain the primary lookup path.
    local labels={
        ["Quests"]="任务",["Auto Quests"]="自动任务",["Other zones"]="其他区域",["Other Zones"]="其他区域",
        ["No guide open"]="未打开指南",["Start guide"]="开始指南",["Browse guides"]="浏览指南",
        ["Free mode"]="自由模式",["Or follow your own quests: Free mode"]="或跟随自己的任务：自由模式",
        ["Meeting Stone"]="集合石",["Marker Bar"]="标记栏",["Dungeons"]="地下城",
        ["Damage Done"]="造成的伤害",["Overall Damage Done"]="总伤害",["Healing Done"]="治疗量",
        ["Objectives"]="目标",["Quest Log"]="任务日志",["Tracked Quests"]="追踪的任务",
        ["Untrack"]="取消追踪",["Track"]="追踪",["Quest Tracker"]="任务追踪",
        ["World Quests"]="世界任务",["Daily Quests"]="日常任务",["Achievements"]="成就",
        ["Show map"]="显示地图",["Hide map"]="隐藏地图",["Show on Map"]="在地图上显示",
        ["General"]="综合",["Combat Log"]="战斗记录",["Guides"]="指南",["Leveling"]="升级",
        ["Next step"]="下一步",["Previous step"]="上一步",["Pause guide"]="暂停指南",
        ["Resume guide"]="继续指南",["Close guide"]="关闭指南",["Complete"]="完成",
        ["Elwynn Forest"]="艾尔文森林",["Stormwind City"]="暴风城",["Dun Morogh"]="丹莫罗",
        ["Durotar"]="杜隆塔尔",["Mulgore"]="莫高雷",["Teldrassil"]="泰达希尔",["Tirisfal Glades"]="提瑞斯法林地",
    }
    local pools={}
    local function reverse(which,x)
        local index=pools[which]
        if not index then
            index={}
            for _,k in ipairs(which=="title" and {"title"} or {"npc","item","object"}) do
                for _,s in pairs(cn52data[k] or {}) do
                    for en,zh in s:gmatch("\001%d+\002([^\001\002]+)\002([^\001\002]+)") do
                        if #en<=384 and not zh:find("[|%c]") then
                            if index[en]==nil then index[en]=zh
                            elseif index[en]~=zh then index[en]=false end
                        end
                    end
                end
            end
            pools[which]=index
        end
        return index[x]
    end
    local function visible(x,plugin)
        if not publicString(x) or #x>512 or not x:find("[a-zA-Z]") or x:find("|H",1,true) then return x end
        local before,name,after,section=prefixed(x)
        if name and not name:find("|",1,true) then
            local direct=reverse(section,name)
            if direct then return before..direct..after end
        end
        local a,t,b,role=split(x)
        if not t then return x end
        if not role and plugin then
            local h,n=t:match("^(.-)(%s+%d+/%d+)$")
            if h and labels[h] then return a..labels[h]..n..b end
            local zone=t:match("^Suggested for you: (.+)$")
            if zone then return a.."建议区域："..(labels[zone] or zone)..b end
            if labels[t] then return a..labels[t]..b end
        end
        local y=reverse((role=="goal" or role=="npc") and "goal" or "title",t)
        if y then return a..y..b end
        return x
    end
    local function forbidden(o)
        return (o.IsForbidden and o:IsForbidden()) or (o.IsProtected and o:IsProtected())
    end
    local function draw()
        if InCombatLockdown and InCombatLockdown() then return end
        local budget,seen=650,{}
        local function repaint(f,isPlugin)
            if not f or forbidden(f) or not f.GetText or not f.SetText then return end
            local x=f:GetText()
            if not publicString(x) then return end
            local y=visible(x,isPlugin)
            if y~=x then f:SetText(y) end
        end
        local function visit(f,d,plugin)
            if not f or seen[f] or budget<1 or d>8 or forbidden(f) then return end
            if f.IsShown and not f:IsShown() then return end
            seen[f]=true;budget=budget-1
            if f.IsObjectType and f:IsObjectType("EditBox") then return end
            if f.GetRegions then
                for _,s in ipairs({f:GetRegions()}) do
                    if s.IsObjectType and s:IsObjectType("FontString") then pcall(repaint,s,plugin) end
                end
            end
            if f.GetChildren then
                for _,child in ipairs({f:GetChildren()}) do visit(child,d+1,plugin) end
            end
        end
        for _,name in ipairs({"QuestWatchFrame","ObjectiveTrackerFrame","QuestLogFrame","QuestMapFrame"}) do
            pcall(visit,_G[name],0,false)
        end
        if not pluginCompatibility then return end
        for _,name in ipairs({"QuestieTracker","QuestieTrackerFrame","Questie_Tracker","QuestieTrackerBaseFrame","QuestHelperFrame","YUIQuestTracker","YUI_QuestTracker","RXPGuidesFrame","RestedXPFrame","GuidelimeFrame","QuestLogExFrame","QuestTrackerFrame","QuestGuideFrame","GuideFrame","YUIDataText","YUI_DataText","MeetingStoneFrame","MarkerBarFrame"}) do
            pcall(visit,_G[name],0,true)
        end
        if UIParent and UIParent.GetChildren then
            for _,f in ipairs({UIParent:GetChildren()}) do
                if budget<=0 then break end
                if not forbidden(f) and f.GetName then
                    local n=f:GetName()
                    if publicString(n) then
                        n=n:lower()
                        if n:match("quest.*track") or n:match("track.*quest") or n:match("quest.*guide")
                            or n:match("^rxpguide") or n:match("^guidelime") or n:match("^restedxp")
                            or n:match("^yui.*guide") or n:match("^yui.*datatext") or n:match("^yui.*markerbar") then
                            pcall(visit,f,0,true)
                        end
                    end
                end
            end
        end
    end
    local pending=false
    local function refresh()
        if pending then return end
        if C_Timer and type(C_Timer.After)=="function" then
            pending=true
            C_Timer.After(0.12,function() pending=false;pcall(draw) end)
        else pcall(draw) end
    end
    local function setup()
        if not CreateFrame then return end
        local listener=CreateFrame("Frame")
        local ownsLocale=false
        listener:SetScript("OnEvent",function(_,event)
            if event=="PLAYER_LOGIN" then
                if ownsLocale and _G.GAME_LOCALE=="zhCN" then _G.GAME_LOCALE=nil end
                ownsLocale=false
                pcall(registerChat)
            end
            pcall(refresh)
        end)
        listener:RegisterEvent("PLAYER_LOGIN")
        for _,ev in ipairs({"PLAYER_ENTERING_WORLD","QUEST_LOG_UPDATE","QUEST_WATCH_LIST_CHANGED","QUEST_WATCH_UPDATE","PLAYER_REGEN_ENABLED","ZONE_CHANGED_NEW_AREA"}) do
            pcall(listener.RegisterEvent,listener,ev)
        end
        -- AceLocale reads this supported selector at NewLocale registration.
        -- Leave explicit user overrides intact. Never replace GetLocale.
        if pluginCompatibility and GetLocale and GetLocale()=="enUS" and _G.GAME_LOCALE==nil and
           type(IsLoggedIn)=="function" and not IsLoggedIn() then
            _G.GAME_LOCALE="zhCN"
            ownsLocale=true
        end
        if IsLoggedIn and IsLoggedIn() then pcall(registerChat);pcall(refresh) end
    end
    pcall(setup)
end
