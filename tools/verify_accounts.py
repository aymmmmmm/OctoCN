"""Exercise real 5.6.6/5.6.7 and current stores with a fictitious account only."""
from lab_tools import *

legacy = FIXTURES / 'LoginStore567.cs'
driver = CS_TESTS / 'LabAccounts570.cs'
with stage('accounts') as (tmp,d):
    d['store567'] = sha(legacy)
    check(d['store567'] == baseline()['5.6.7']['code']['LoginStore.cs'], 'legacy store fixture')
    versions = {}
    for key in ('567','570'):
        old = key == '567'
        case = driver
        if old:
            # Keep the legacy type isolated. Both use the current filesystem safety checks.
            case = tmp / 'OldStore.cs'
            case.write_text('namespace Legacy {\n' + legacy.read_text(encoding='utf8') +
                            '\n}\nnamespace Legacy {\n' + driver.read_text(encoding='utf8') +
                            '\n}\n', encoding='utf8')
        details = {}
        program = build(tmp,details,case,entry='Legacy.CrossVersion' if old else 'CrossVersion',
                        resources=False)
        path = tmp / ('fixture'+key+'.exe')
        program.rename(path)
        versions[key] = path
        d[key] = details['code']
    d['result'] = []
    for version,action in [('567','seed'),('570','edit'),('567','read'),('570','read')]:
        x = run(tmp,[versions[version],action]).strip()
        check(x=='PASS '+action,'account round trip')
        print(version,x)
        d['result'].append(version+' '+x)
