"""Exercise the original and translated 70938 tooltip module through both #141 call sites."""
from lab_tools import *
import re
ui=src.parents[1]/'_references'/'forever_ui'/'Interface'/'AddOns'
def audit(lua51=False):
    with stage('141' if not lua51 else '141-51') as (tmp,d):
        game=ui/'Blizzard_GameTooltip/Mainline/GameTooltip.lua'
        private=ui/'Blizzard_PrivateAurasUI/Mainline/PrivateAurasTooltip.lua'
        ref=ui/'Blizzard_SharedXMLGame/Tooltip/TooltipDataHandler.lua'
        d['reference']={f.name:sha(f) for f in [game,private,ref]}
        d['test']=sha(src/'Host141.lua')
        line=game.read_text('utf-8-sig').splitlines()[950]
        check(line=='GameTooltipDataMixin = CreateFromMixins(TooltipDataHandlerMixin);','line 951')
        call=private.read_text('utf-8-sig').splitlines()[0]
        check(call.startswith('AddTooltipDataAccessor(GameTooltipDataMixin, "SetUnitPrivateAura"'),'line 1')
        (tmp/'game.lua').write_text(line)
        (tmp/'private.lua').write_text(call)
        driver=(src/'LabScripts.cs').read_text('utf8').replace('string lua=Encoding.UTF8.GetString(improved);','File.WriteAllBytes("off.lua",Utf(disabled));string lua=Encoding.UTF8.GetString(improved);')
        (tmp/'test.cs').write_text(driver,'utf8')
        exe=build(tmp,d,tmp/'test.cs')
        run(tmp,[exe,fixture()])
        runfile=tmp/'before-5613055.lua'
        d['ref_same_no_bom_normalized']=ref.read_text('utf-8-sig')==runfile.read_text('utf-8-sig')
        d['sizes']={}
        d['results']={}
        if lua51:
            # A test-only Lua runtime lives entirely inside this owned stage.
            run(tmp,[sys.executable,'-m','pip','--disable-pip-version-check','install','--no-input','--only-binary=:all:','--no-cache-dir','--no-deps','--target',tmp/'pkgs','lupa==2.6'],timeout=90)
            (tmp/'test51.py').write_text("""import sys,pathlib
sys.path.insert(0,'pkgs')
from lupa.lua51 import LuaRuntime
lua=LuaRuntime(encoding=None)
load=lambda p:pathlib.Path(p).read_text('utf-8-sig').encode()
fn=lua.execute(load(sys.argv[1]))
print(fn(load(sys.argv[2]),b'module',sys.argv[3].encode(),load('game.lua'),load('private.lua')).decode())
""")
        for name,f in [('original',runfile),('translated',tmp/'after-5613055.lua'),('no-plugin',tmp/'off.lua')]:
            text=f.read_text('utf-8-sig')
            d['sizes'][name]=[f.stat().st_size,sha(f),hashlib.md5(f.read_bytes()).hexdigest()]
            d[name]={t:text.count(t) for t in ('function AddTooltipDataAccessor(', 'TooltipDataHandlerMixin = {','function TooltipDataHandlerMixin:')}
            for locale in ['enUS','zhCN']:
                cmd=[sys.executable,'-B','test51.py'] if lua51 else ['lua']
                reply=run(tmp,[*cmd,src/'Host141.lua',f.name,locale]).strip()
                check('loaded | mixin | accessor | dispatch | locale' in reply,'call sites')
                d['results'][name+'-'+locale]=reply
                print(name,locale,reply)
        print(d['sizes'])
if __name__=='__main__':audit('--51' in sys.argv)
