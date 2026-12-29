"""Generate compact lengths/kinds only. Content hashes must match a verified 5.6.1 alias list, checked again at install time."""
import hashlib,gzip,json,os,struct,zipfile,io
from pathlib import Path
root=Path(__file__).resolve().parent
prior=Path(os.environ['PREV_RUN'])
ledger=json.loads((prior/'rollback-ledger.json').read_bytes())
expected={90430:'b7b89d513f50f8c9d8fd661acf1b48963e946f05b2f52d4b2119be2e9db3233e',
          100387:'c0c56551d276b5cec1374d768b6d367b4705b2ec632c96a652cad423e8e3a644'}
def string(f):
    n=k=0
    while True:
        b=f.read(1)[0]
        n|=(b&127)<<k;k+=7
        if b<128:break
    return f.read(n).decode('ascii')
buf=bytearray()
kinds=['AVI-VP9','BLP2','SKIN','MD21','MD20','REVM','AFM2','RVXT','custom-zero-header','fallback-text']
with zipfile.ZipFile(prior/ledger['zip']) as z:
    for count,digest in expected.items():
        data=z.read(next(n for n,h in ledger['files'].items() if h==digest and n.endswith('/zhCN-references.bin')))
        if hashlib.sha256(data).hexdigest()!=digest:raise ValueError('alias input')
        f=io.BytesIO(data)
        if struct.unpack('<ii',f.read(8))!=(560,count):raise ValueError('alias count')
        last=0
        buf.extend(struct.pack('<i',count))
        size=0
        for _ in range(count):
            fid,stored,raw=struct.unpack('<i64xii',f.read(76))
            spec=string(f);kind=string(f);custom=f.read(1)
            if fid<=last or min(stored,raw)<=0 or not spec or not custom:raise ValueError('record')
            buf.extend(struct.pack('<iB',raw,kinds.index(kind)))
            last=fid;size+=stored
        if f.read(1):raise ValueError('extra')
        print(count,size)
b=gzip.compress(buf,compresslevel=9,mtime=0)
(root/'AliasSizes.gz').write_bytes(b)
print('hint bytes',len(b),hashlib.sha256(b).hexdigest())