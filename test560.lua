-- Exercise the generated host in a mock environment. Never load game scripts.
local n=0
local disabled=arg[2]=="off"
local function eq(got,want,why)
    assert(got==want,(why or "value").." expected "..tostring(want)..", got "..tostring(got))
    n=n+1
end
local function probe(locale,manual,late,modern,combat)
    local frames,filters,hits={}, {}, {}
    local secret="|Hitem:4562|h[Severing Axe of the Bear]|h secret"
    local env=setmetatable({
        Enum={TooltipDataType={Item=0,Spell=1,Unit=2,Object=3,Talent=4},TooltipDataLineType={ItemName=7}},
        GetLocale=function()return locale end,
        IsLoggedIn=function()return late end,
        issecretvalue=function(x)return x==secret end,
        InCombatLockdown=function()return combat end,
        GAME_LOCALE=manual,
        CreateFrame=function()
            local fr={RegisterEvent=function()end,SetScript=function(self,k,f)self[k]=f end,UnregisterEvent=function()end}
            frames[#frames+1]=fr
            return fr
        end
    },{__index=_G})
    env._G=env
    local function add(e,f)
        filters[e]=f;hits[e]=(hits[e] or 0)+1
    end
    if modern then env.ChatFrameUtil={AddMessageEventFilter=add} else env.ChatFrame_AddMessageEventFilter=add end
    local targets={
        {"Kobold Vermin slain: 0/10","消灭狗头人歹徒: 0/10"},
        {"Kobold Vermin slain: 9 / 10","消灭狗头人歹徒: 9 / 10"},
        {"Kill Kobold Vermin: 1/10","消灭狗头人歹徒: 1/10"},
        {"0/10 Kobold Vermin slain","0/10 消灭狗头人歹徒"},
        {"|cffffff00Kobold Vermin slain: 0/10|r","|cffffff00消灭狗头人歹徒: 0/10|r"},
        {"|cffffff00Kobold Vermin|r slain: 0/10","消灭|cffffff00狗头人歹徒|r: 0/10"},
        {"|cffffff00Kobold Vermin slain|r: 0/10","|cffffff00消灭狗头人歹徒|r: 0/10"},
        {"Kobold Vermin slain: |cff00ff003/10|r","消灭狗头人歹徒: |cff00ff003/10|r"},
        {"|cffffff000/10|r Kobold Vermin slain","|cffffff000/10|r 消灭狗头人歹徒"},
        {"0 / 10 |cffffff00Kobold Vermin|r","0 / 10 |cffffff00狗头人歹徒|r"},
        {"[5] A Threat Within","[5] 身边的危机"},
        {"Unknown Target slain: 0/10"},{"Kobold Vermin slain: ?/10"},{"[5] Kill Kobold Vermin"},
        {"|Hquest:783|h[A Threat Within]|h"},{"消灭狗头人歹徒: 0/10"},
        {"Kobold Vermin slain: 1/10","",true}
    }
    local regions={}
    for i,t in ipairs(targets)do
        regions[i]={x=t[1],IsForbidden=function()return t[3]end,IsObjectType=function(_,k)return k=="FontString"end,
            GetText=function(self)return self.x end, SetText=function(self,s)self.x=s end}
    end
    env.QuestWatchFrame={GetRegions=function()return (table.unpack or unpack)(regions)end}
    local native=env.GetLocale
    assert(loadfile(disabled and "off.lua" or "test-host.lua","t",env))()
    eq(env.GetLocale,native)
    eq(env.GAME_LOCALE,manual or (not disabled and locale=="enUS" and not late and "zhCN" or nil),"early locale")
    for k=1,2 do for _,r in ipairs(frames)do if r.OnEvent then r:OnEvent("PLAYER_LOGIN") end end end
    eq(env.GAME_LOCALE,manual,"release")
    eq(env.GetLocale(),locale,"runtime")
    local lookup=env.OctoCN52Lookup
    eq(lookup("progress",578,"Locate the haunted island: 0/1"),"找到闹鬼的岛屿: 0/1")
    eq(lookup("progress",41110,"1/1 Win a battle in Blood Ring"),"1/1 在血环中赢得一场战斗")
    eq(lookup("spell",12284,"[Deprecated] Mace Specialization"),"[已废弃] 锤类武器专精")
    eq(lookup("spell",12284,"Mace Specialization [changed]"),"Mace Specialization [changed]")
    eq(lookup("object",173221,"Horde Mailbox"),"部落邮箱")
    eq(lookup("npc",62081,"Jerry Gallywix"),"杰里·加里维克斯")
    eq(lookup("npc",62081,"Jerry Gallywix slain: 0/1"),"消灭杰里·加里维克斯: 0/1")
    eq(lookup("npc",62081,"0/1 Jerry Gallywix"),"0/1 杰里·加里维克斯")
    eq(lookup("object",173221,"|cffffff00Horde Mailbox|r: 0/1"),"|cffffff00部落邮箱|r: 0/1")
    eq(lookup("npc",62082,"Jerry Gallywix slain: 0/1"),"Jerry Gallywix slain: 0/1")
    if arg[1] then
        local f=assert(io.open(arg[1],"rb"))
        local src=f:read("*a");f:close()
        local pairs560=assert(load(src.."\nreturn cn560Pairs","verified-test","t",{}))()
        for k,group in pairs(pairs560)do for id,p in pairs(group)do
            local y=p[2]:gsub("%$B","\n")
            eq(lookup(k,id,p[1]),y)
            eq(lookup(k,id,p[1].." changed"),p[1].." changed")
            eq(lookup(k,4000000000,p[1]),p[1])
        end end
        local p=pairs560.story[1116]
        local x=p[1]:gsub("%$n","冒险者")
        eq(lookup("story",1116,x),(p[2]:gsub("%$n","冒险者"):gsub("%$B","\n")))
        x=x:gsub("冒险者","其他人",1)
        eq(lookup("story",1116,x),x)
        x=pairs560.story[55025][1]:gsub("10 Cherry","11 Cherry")
        eq(lookup("story",55025,x),x)
        x=pairs560.objective[8079][1]:gsub("Revered","Honored")
        eq(lookup("objective",8079,x),x)
    end
    for i,t in ipairs(targets)do eq(regions[i].x,(combat or t[3]) and t[1] or t[2] or t[1],t[1])end
    for _,event in ipairs({"SAY","LOOT","RAID_WARNING","BN_WHISPER","BN_WHISPER_INFORM","COMMUNITIES_CHANNEL","SYSTEM","GUILD"}) do
        local ev="CHAT_MSG_"..event
        eq(hits[ev],1,ev)
        local function check(x,want)
            local suppress,y,who,p,q,r=filters[ev](nil,ev,x,"Sender",nil,123,false)
            eq(suppress,false);eq(y,want,x)
            if want then eq(who,"Sender");eq(p,nil);eq(q,123);eq(r,false) end
        end
        local raw="|cffaabbcc|Hitem:4562:0:0:-7:12:0|h[Severing Axe of the Bear]|h|r"
        local zh="|cffaabbcc|Hitem:4562:0:0:-7:12:0|h[野熊之斩首之斧]|h|r"
        check("Severing Axe "..raw.." ! "..raw,"Severing Axe "..zh.." ! "..zh)
        check("|Hitem:4562|h[Severing Axe]|h","|Hitem:4562|h[斩首之斧]|h")
        check("|Hitem:4562|h[Severing Axe 野熊之]|h","|Hitem:4562|h[野熊之斩首之斧]|h")
        check(zh);check(secret);check("Severing Axe of the Bear")
        check("|Hitem:4563|h[Severing Axe of the Bear]|h")
        check("|Hitem:4562|h[Severing Axe of the Unknown]|h")
        check("|Hitem:4562BAD|h[Severing Axe of the Bear]|h")
        check("|Hplayer:4562|h[Severing Axe]|h")
        check("||Hitem:4562|h[Severing Axe]|h")
        check("|Hitem:4562|h[Severing Axe]|H")
        check(("a"):rep(1100)..raw)
    end
end
probe("enUS",nil,false,true,false)
probe("zhCN",nil,false,false,false)
probe("enUS","frFR",false,false,true)
probe("enUS",nil,true,true,false)
for _,k in ipairs({"zhTW","deDE","frFR","esES","ruRU","koKR"})do probe(k,nil,false,true,false)end
print("display checks passed "..n)
