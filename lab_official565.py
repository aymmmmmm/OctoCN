from lab_tools import *
import re,struct
with stage('official-flow') as (tmp,m):
 prior=json.loads((Path(os.environ['P4'])/'launcher-flow.json').read_bytes())
 f=tmp/'app.asar'
 shutil.copyfile(Path(os.environ['LOCALAPPDATA'])/'Programs/OctoLauncher/resources/app.asar',f)
 check(sha(f)==prior['app_sha256'],'official version changed')
 with f.open('rb') as stream:
    v=struct.unpack('<4I',stream.read(16))
    doc=json.loads(stream.read(v[-1]))
    def scripts(tree,prefix=''):
        for key,item in tree['files'].items():
            path=prefix+key
            if 'files' in item:
                yield from scripts(item,path+'/')
            elif path.endswith(('.js','.html','.json')) and 'offset' in item:
                stream.seek(8+v[1]+int(item['offset']))
                yield path,stream.read(item['size']).decode('utf-8')
    items=dict(scripts(doc['files']['out']))
 js=items['main/index.js']
 lines=js.splitlines()
 check(hashlib.sha256(js.encode()).hexdigest()==prior['js_sha256'],'app JS')
 def part(a,b):return '\n'.join(lines[a-1:b])

 renderer=next(v for k,v in items.items() if k.startswith('renderer/') and k.endswith('.js'))
 prefs=sorted(set(re.findall(r'Preferences[.]data(?:[?])?[.]([a-zA-Z]+)',part(8124,9211))))
 cfg=Path('../octo-zhcn-research-70938')
 old=json.loads((cfg/'evidence.json').read_bytes())
 cases=json.loads((cfg/'config-results.json').read_bytes())
 main=part(8124,9211)
 points={
   'UI translation':('setLang(pref.locale)' in renderer and 'const zhCN =' in renderer),
   'separate play routes':('launcher: launcherRouter' in part(9448,9459) and 'forever: foreverRouter' in part(9448,9459)),
   'regular launcher language path':('Preferences.data.patchedLocale !== Preferences.data.locale' in part(5875,6002) and 'await patchConfig(true)' in part(5875,6002)),
   'Forever preferences exclude language':not re.search('locale|language|args',part(7964,7981),re.I) and 'locale' not in prefs and 'patchedLocale' not in prefs and 'patchConfig(' not in main,
   'separate folder':('installDir, gameFolder' in part(8213,8216)),
   'existing config preserved in JS initialization':('pathExists(file)' in part(8535,8544) and 'manifest.config' in part(8535,8544) and main.count('this.#ensureConfig(')==1 and 'ensureConfig' in part(8766,8766)),
   'argumentless Play':('api.forever.play.useMutation()' in renderer and 'mutation(() => Forever.play())' in part(9442,9442) and 'async play()' in part(9019,9019)),
   'one launch verb':('this.#svptr(["launch"])' in part(9019,9051) and 'config' not in part(9019,9051).lower()),
   'windows argv':('let argv = [...args, game];' in part(8401,8409) and 'if (isLinux) {' in part(8409,8409) and 'child_process.execFile(' in part(8460,8464) and 'argv,' in part(8460,8464)),
   'second instance only shows launcher':('mainWindow.focus()' in part(9551,9559) and 'play(' not in part(9551,9559)),
   'no exposed language argument in shipped UI':not any(t in x for x in items.values() for t in ('textLocale','audioLocale','--locale','-config ','launchArgs','gameArgs')),
   'matching historical package':old['app_sha256']==sha(f) and old['product'].endswith('b70938-prod20'),
   'previous six config trials':len(cases)==6 and all(i['lang']==old['config']==['SET textLocale "enUS"','SET audioLocale "enUS"'] for i in cases)
 }
 m.update(files={n:hashlib.sha256(b.encode()).hexdigest() for n,b in items.items()},checked=points,app_sha256=sha(f),
         foreverPreferences=prefs,version=prior['version'],manifest=old['product'],config=old['config'],previousCases=cases,
         ranges={str(a)+'-'+str(b):hashlib.sha256(part(a,b).encode()).hexdigest() for a,b in [(5875,6002),(7964,7981),(8124,9211),(8401,8464),(8535,8544),(9019,9051),(9425,9457),(9551,9559)]},
         launched=False,GetLocale=None)
 check(all(points.values()),'unexpected '+str([k for k,v in points.items() if not v]))
 print('official package',prior['version'],'checks',len(points),'preference accesses',prefs)

