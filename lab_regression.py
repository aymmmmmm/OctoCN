"""Headless regression suites with a separate scratch directory per fixture."""
from lab_tools import *
def suite(entries):
    with stage('regression') as (tmp,m):
        helper=(src/'Phases.cs').read_text('utf8').split('    static void Reject(')[0]
        m['suites']={}
        errors=[]
        build(tmp,m,src/'LabContract.cs')
        csc=Path(os.environ['WINDIR'])/'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
        for entry in entries:
            check(entry in {'Recovery','Phases','LocaleCases','TextureCases','SmartCases','R3Cases'},'only checked console drivers')
            if entry=='Phases':
                previous=tmp/'native553'
                previous.mkdir()
                baseline='8fdae49e7fce376de3d3913557c633c9d1b075c0'
                for n in ['CascEngine.cs','CascBuilders.cs','Install.cs','DynamicPatchers.cs','Window.cs','Updates.cs','Resources.cs','Schema.cs','Difference.cs']:
                    content=subprocess.check_output(['git','show',baseline+':'+n],cwd=os.environ['OCTOCN_R3'],creationflags=subprocess.CREATE_NO_WINDOW)
                    (previous/n).write_bytes(content)
                text=helper.replace('class Phases','class LegacyProbe')+(src/'LabControl553.cs').read_text('utf8')
                (tmp/'probe.cs').write_text(text,'utf8')
                run(tmp,[csc,'/nologo','/optimize+','/codepage:65001','/platform:x64','/define:TEST','/main:LegacyProbe','/out:probe.exe',
                    '/r:System.Security.dll','/r:System.IO.Compression.dll','/r:System.Windows.Forms.dll','/r:System.Drawing.dll',
                    '/resource:Tooltip556.gz,Tooltip556.gz','Map.cs','probe.cs',*previous.glob('*.cs')])
                m['control']=run(tmp,[tmp/'probe.exe',tmp/'control'/'cases'])
                print(m['control'])
            driver=(src/(entry+'.cs')).read_text('utf-8-sig')
            if entry=='TextureCases':
                driver=driver.replace('public static void Main(string[] args) {','public static void Main(string[] args){try{TextureTest(args);}catch(Exception ex){Console.WriteLine(ex);Environment.ExitCode=1;}} static void TextureTest(string[] args){')
            if entry=='LocaleCases':
                driver=driver.replace('5.6.0/enUS/enUS/', '5.6.3/enUS/enUS/')
                (tmp/'fixture.cs').write_text(helper.replace('class Phases','class LocaleFixture').replace('static string Make','public static string Make')+'}\n','utf8')
            if entry in ('SmartCases','R3Cases'):
                driver=helper.replace('class Phases','partial class '+entry)+'}\ninternal static partial class'+driver.split('internal static partial class',1)[1]
            check('new Window(' not in driver and 'MessageBox' not in driver and 'Application.Run' not in driver and ('Process.Start(' not in driver or 'CreateNoWindow=true' in driver),'UI excluded')
            (tmp/'driver.cs').write_text(driver,'utf8')
            app=tmp/(entry+'.exe')
            source=['Map.cs','driver.cs']+(['fixture.cs'] if entry=='LocaleCases' else [])
            cmd=[csc,'/nologo','/optimize+','/codepage:65001','/platform:x64','/define:TEST,OFFLINE_LAB',
                '/main:'+entry,'/out:'+str(app),'/r:System.Security.dll','/r:System.IO.Compression.dll','/r:System.Windows.Forms.dll','/r:System.Drawing.dll',
                '/resource:Tooltip556.gz,Tooltip556.gz','/resource:'+str(src/'AliasSizes.gz')+',AliasSizes.gz',*source,*[src/n for n in m['code']]]
            try:
                run(tmp,cmd)
                result=run(tmp,[app,tmp/entry/'cases'])
                m['suites'][entry]=result.strip()
                print(entry,result.strip()[-340:],flush=True)
            except subprocess.CalledProcessError as e:
                m['suites'][entry]={'failed':(e.stdout+e.stderr).decode('utf8','replace')[:900]}
                errors.append(entry)
        check(not errors,'failed '+str(errors))
if __name__=='__main__':suite(sys.argv[1:] or ['Recovery','LocaleCases','Phases','TextureCases','SmartCases','R3Cases'])
