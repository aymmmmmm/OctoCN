"""Synthetic rollback fixtures. No installed client or personal files."""
from lab_tools import *

for label in ('R2Cases','R3Cases','LabFaults'):
    with stage(label) as (tmp,record):
        archive = label == 'LabFaults'
        driver = build(tmp,record,CS_TESTS/(label+'.cs'),
                       entry='Installer' if archive else label, lab=archive,
                       additional=[] if archive else [CS_TESTS/'SyntheticPhase.cs'])
        args = [] if archive else ['fixture']
        record['result'] = run(tmp,[driver,*args]).strip()
        if archive:
            check('PASS ' in record['result'],'archive fault cases')
        else:
            check('OK ' in record['result'],'interruption cases')
        print(label,record['result'])

with stage('casc-phases') as (tmp,record):
    cases = ['PhaseStorage','PhaseHistory','PhaseQuota','PhaseContent','PhaseRecovery']
    driver = build(tmp,record,CS_TESTS/'PhaseDriver.cs',entry='PhaseDriver',dual_test=True,
                   additional=[CS_TESTS/(name+'.cs') for name in ['SyntheticPhase',*cases]])
    record['result'] = run(tmp,[driver]).strip()
    for name in cases:
        check('PASS '+name in record['result'],'missing '+name)
    print(record['result'])
