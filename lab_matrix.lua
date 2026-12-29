-- Offline behavior test. Geometry and fonts are mock properties, never rendered.
local result=assert(io.open("matrix.csv","wb"))
result:write("locale,width,height,uiScale,fontMultiplier,plugin,quest,combat,protected,tooltip,layout\n")
local n=0
local function exercise(locale,enabled)
    local state={combat=false,width=1920,height=1080,ui=1,font=1}
    local callbacks,timers={},{}
    local function runEvent(key)
        for _,row in ipairs(callbacks)do
            if row.events[key] and row.OnEvent then row:OnEvent(key) end
        end
    end
    local function flush()
        local pending=timers
        timers={}
        for _,fn in ipairs(pending)do fn() end
    end
    local function label(value,protected,forbidden)
        local t={text=value,writes=0,layout=0}
        function t:IsObjectType(k)return k=="FontString" end
        function t:IsProtected()return protected end
        function t:IsForbidden()return forbidden end
        function t:GetFont()return "FixtureFont",14*state.font,"" end
        function t:GetPoint()return "TOPLEFT",state,"TOPLEFT",state.width/(8*state.ui),-state.height/(6*state.ui) end
        function t:GetText()return self.text end
        function t:SetText(x)self.text=x;self.writes=self.writes+1 end
        function t:SetFont()self.layout=self.layout+1 end
        t.SetWidth=t.SetFont;t.SetHeight=t.SetFont;t.SetPoint=t.SetFont
        t.SetScale=t.SetFont;t.ClearAllPoints=t.SetFont;t.SetSize=t.SetFont
        return t
    end
    local good,locked,hidden,typed,guide,target,unknown,secret=label(""),label("",true),label("",false,true),label(""),label(""),label(""),label(""),label("")
    local protected="0/10 Kobold Vermin slain"
    local env=setmetatable({
        Enum={TooltipDataType={Item=0,Spell=1,Unit=2,Object=3,Talent=4},TooltipDataLineType={ItemName=7}},
        GetLocale=function()return locale end,IsLoggedIn=function()return false end,
        issecretvalue=function(x)return x==protected end,InCombatLockdown=function()return state.combat end,
        GetPhysicalScreenSize=function()return state.width,state.height end,
        UIParent={GetEffectiveScale=function()return state.ui end},
        C_Timer={After=function(_,fn)timers[#timers+1]=fn end},
        QuestWatchFrame={GetRegions=function()return good,locked,hidden,unknown,secret end,
            GetChildren=function()return {IsObjectType=function(_,k)return k=="EditBox" end,GetRegions=function()return typed end} end},
        QuestieTracker={GetRegions=function()return guide end},
        TargetFrame={GetRegions=function()return target end},
        CreateFrame=function()
            local row={events={}}
            function row:RegisterEvent(k)self.events[k]=true end
            function row:UnregisterEvent(k)self.events[k]=nil end
            function row:SetScript(k,f)self[k]=f end
            callbacks[#callbacks+1]=row
            return row
        end
    },{__index=_G})
    env._G=env
    local localeFunction=env.GetLocale
    local tip=assert(loadfile(enabled and "test-host.lua" or "off.lua","t",env))()
    runEvent("PLAYER_LOGIN");flush()
    for _,size in ipairs({{1366,768},{1920,1080},{2560,1440},{3440,1440}})do
        state.width=size[1];state.height=size[2]
        state.ui=1 -- fixed multiplier, independent from the settings font size
        for j=7,15 do
            state.font=j/10
            local count=(j-7).."/10"
            local original="Kobold Vermin slain: "..count
            local wanted="消灭狗头人歹徒: "..count
            for _,obj in ipairs({good,locked,hidden,typed,target})do obj.text=original;obj.writes=0 end
            guide.text="Objectives";guide.writes=0
            unknown.text="Unmapped Target slain: "..count
            secret.text=protected
            local font,height=good:GetFont()
            local _,parent,_,x,y=good:GetPoint()
            runEvent("QUEST_WATCH_UPDATE")
            state.combat=true
            flush()
            runEvent("QUEST_LOG_UPDATE");flush()
            assert(good.text==original and good.writes==0 and guide.writes==0,"combat write")
            local line={type=0}
            local frame={processingInfo={tooltipData={type=1,id=51598,lines={{}}}}}
            local c,bonus,span="0.75",tostring(20+j*2),"4.5"
            local input="Reduces the cooldown of Shield Slam by "..c.." sec., and using this ability will also grant you an extra "..bonus.."% chance to block the next attack within "..span.." sec."
            local zh="盾牌猛击的冷却时间减少"..c.."秒，使用盾牌猛击会使你有"..bonus.."%几率在"..span.."秒内格挡下一次攻击。"
            local translated=tip(frame,line,input)
            assert(translated==zh,"combat tooltip data "..tostring(translated))
            local altered=input:gsub("this ability","it")
            assert(tip(frame,line,altered)==altered,"unknown variant")
            assert(tip(frame,line,input:gsub("Slam","Block"))==input:gsub("Slam","Block"),"different spell text")
            state.combat=false
            runEvent("PLAYER_REGEN_ENABLED");flush()
            assert(good.text==wanted and good.writes==1,"quest counter")
            assert(guide.text==(enabled and "目标" or "Objectives"),"plugin choice")
            runEvent("QUEST_WATCH_UPDATE");flush()
            assert(good.writes==1 and guide.writes==(enabled and 1 or 0),"duplicate paint")
            for _,obj in ipairs({locked,hidden,typed,target,unknown,secret})do assert(obj.writes==0 and obj.layout==0,"forbidden or unknown")end
            local file,newHeight=good:GetFont()
            local _,newParent,_,newX,newY=good:GetPoint()
            assert(file==font and height==newHeight and parent==newParent and newX==x and newY==y)
            assert(good.layout==0 and guide.layout==0 and env.GetLocale==localeFunction and env.GetLocale()==locale and env.GAME_LOCALE==nil)
            result:write(string.format("%s,%d,%d,%.1f,%.1f,%s,ok,ok,ok,ok,untouched\n",locale,state.width,state.height,state.ui,state.font,tostring(enabled)))
            n=n+1
        end
    end
end
for _,code in ipairs({"zhCN","zhTW","enUS","deDE","frFR","esES","ruRU","koKR"})do
    exercise(code,true);collectgarbage("collect")
    exercise(code,false);collectgarbage("collect")
end
result:close()
assert(n==576)
print("mock state matrix passed "..n)
