-- Simulated startup inputs, not a runtime measurement. Only the generated localized host executes.
local out=assert(io.open("locale-model.csv","wb"))
out:write("native_input,text_input,ui_input,plugin,already_registered,manual,early,during_login,after_login,api_same,translated\n")
local runs=0
-- Compile our generated scripts once. Each scenario gets a new closure and environment.
local precompiled={}
for _,file in ipairs({"test-host.lua","off.lua"}) do
    precompiled[file]=string.dump(assert(loadfile(file,"t",{})))
end
local function probe(native,text,ui,enabled,late,manual,switch)
    local frames={}
    local login=late
    local rawLocale=function()return native end
    local env=setmetatable({
        Enum={TooltipDataType={Item=0,Spell=1,Unit=2,Object=3,Talent=4},TooltipDataLineType={ItemName=7}},
        GetLocale=rawLocale, GetCVar=function(k)if k=="textLocale" then return text end end,
        IsLoggedIn=function()return login end, InCombatLockdown=function()return false end,
        GAME_LOCALE=manual,UI_LOCALE=ui,
        CreateFrame=function()
          local f={events={}}
          function f:RegisterEvent(k) self.events[k]=true end
          function f:UnregisterEvent(k) self.events[k]=nil end
          function f:SetScript(k,cb) self[k]=cb end
          frames[#frames+1]=f;return f
        end
    },{__index=_G})
    env._G=env
    local function intact()
        assert(env.GetLocale==rawLocale and env.GetLocale()==native and env.UI_LOCALE==ui)
        assert(env.GetCVar("textLocale")==text)
    end
    local name=enabled and "test-host.lua" or "off.lua"
    local host=assert(load(precompiled[name],"@"..name,"b",env))
    host()
    local allowed=enabled and not late and native=="enUS" and manual==nil
    local early=env.GAME_LOCALE
    assert(early==(allowed and "zhCN" or manual),"unexpected early selector")
    intact()
    if switch then env.GAME_LOCALE="koKR" end
    local current=env.GAME_LOCALE
    login=true
    for _=1,2 do
        for _,row in ipairs(frames)do if row.events.PLAYER_LOGIN and row.OnEvent then row:OnEvent("PLAYER_LOGIN")end end
        intact();assert(env.GAME_LOCALE==(switch and "koKR" or manual),"external choice")
    end
    assert(env.OctoCN52Lookup("progress",578,"Locate the haunted island: 0/1")=="找到闹鬼的岛屿: 0/1")
    assert(env.OctoCN52Lookup("npc",62081,"Jerry Gallywix")=="杰里·加里维克斯")
    assert(env.OctoCN52Lookup("npc",62081,"unrecognized name")=="unrecognized name")
    local fields={native,text,ui,tostring(enabled),tostring(late),manual or "-",early or "-",current or "-",env.GAME_LOCALE or "-","yes","yes"}
    out:write(table.concat(fields,",").."\n");runs=runs+1
end
for _,native in ipairs({"enUS","zhCN"}) do
 for _,text in ipairs({"enUS","zhCN"}) do
  for _,ui in ipairs({"enUS","zhCN"}) do
   for _,enabled in ipairs({true,false}) do
    for _,late in ipairs({true,false}) do
     for _,previous in ipairs({"-","zhCN","deDE"}) do
      for _,changed in ipairs({true,false}) do
       local manual=previous
       if previous=="-" then manual=nil end
       probe(native,text,ui,enabled,late,manual,changed)
       collectgarbage("collect")
      end
     end
    end
   end
  end
 end
end
out:close()
assert(runs==192)
print("simulated locale cases",runs)
