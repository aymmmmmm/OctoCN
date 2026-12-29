"""Real R3 source and 5.6 upgrade on one deterministic synthetic fixture."""
from lab_tools import *
def upgrade():
    r3=Path(os.environ['OCTOCN_R3']).resolve()
    reviewed=json.loads((r3/'dist/5.5.13-R3/code-review-684b5d16ba4a.json').read_bytes())
    check(reviewed['all_passed'] and all(sha(r3/n)==h for n,h in reviewed['sources'].items()),'R3 snapshot')
    with stage('upgrade') as (tmp,m):
        helper=(src/'Phases.cs').read_text(encoding='utf8').split('    static void Reject(')[0].replace('class Phases','class UpgradeFixture').replace('static string Make','public static string Make')+'}\n'
        (tmp/'make.cs').write_text(helper,encoding='utf8')
        for branch,source in [('old',r3),('current',src)]:
            d=m[branch]={}
            build(tmp,d,src/'LabUpgrade.cs',source=source,additional=[tmp/'make.cs'],lab=branch=="current").rename(tmp/(branch+'.exe'))
        check(m['old']['rule_hash']==reviewed['rules']['sha256'],'R3 rules')
        m['tests']={}
        for key in ('legacy','broken','inspect','upgrade','future','restore'):
            version='old' if key in ('legacy','inspect','future') else 'current'
            msg=run(tmp,[tmp/(version+'.exe'),key])
            m['tests'][key]=msg;print(key,msg,flush=True)
if __name__=='__main__':upgrade()
