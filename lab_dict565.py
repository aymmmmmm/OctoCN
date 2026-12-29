from lab_tools import *
import re
with stage('dictionary') as (tmp,m):
    driver=tmp/'proof.cs'
    content=(src/'LabScripts.cs').read_text('utf8')
    driver.write_text(content.replace('var parts=TipParts(raw,improved,carriers);',r'''
                    const string providerEnd="return cn8Tip(frame,line,x)\nend";
                    string originalProvider=Encoding.UTF8.GetString(improved);
                    File.WriteAllBytes("previous.lua",Utf(originalProvider.Substring(0,originalProvider.IndexOf(providerEnd,StringComparison.Ordinal)+providerEnd.Length)));
                    var parts=TipParts(raw,improved,carriers);'''),encoding='utf8')
    run(tmp,[build(tmp,m,driver),fixture()])
    m['test']=sha(src/'Dictionary565.lua')
    m['output']=run(tmp,['lua',src/'Dictionary565.lua'])
    print(m['output'])
    m['totals']=list(map(int,re.findall(r'\d+',m['output'].split('totals')[-1])))
    m['providers']={p.stem:sha(p) for p in tmp.glob('part*.lua')}
