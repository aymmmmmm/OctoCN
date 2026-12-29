"""Exercise compact reference proof, real decode fallback and readback lifetime."""
from lab_tools import *
def main():
    root=fixture()
    prior=Path(os.environ['PREV_RUN'])
    ledger=json.loads((prior/'rollback-ledger.json').read_bytes())
    proof='b7b89d513f50f8c9d8fd661acf1b48963e946f05b2f52d4b2119be2e9db3233e'
    with stage('speed') as (tmp,m):
        with zipfile.ZipFile(prior/ledger['zip']) as z:
            data=z.read(next(n for n,h in ledger['files'].items() if h==proof and n.endswith('/zhCN-references.bin')))
        check(hashlib.sha256(data).hexdigest()==proof,'reference')
        (tmp/'reference.bin').write_bytes(data)
        exe=build(tmp,m,src/'LabSpeed.cs',resources=False)
        m['result']=run(tmp,[exe,root])
        check('320 real textures' in m['result'],'completion')
        print(m['result'])
if __name__=='__main__':main()
