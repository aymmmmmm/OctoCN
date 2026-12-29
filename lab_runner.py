"""Create a verified disposable 70938 fixture and run the sealed offline audit."""
import argparse, json, os, shutil, subprocess, sys, tempfile, uuid
from pathlib import Path
from lab_copy import check, clean, make, plain, sha, verify

NAME='OctoCN-5.6.0-Experimental-zhCN-Offline-x64.exe'
HERE=Path(__file__).resolve().parent

def audit(client,art,output):
    check(sys.platform=='win32' and sys.version_info>=(3,12),'需要 Windows 和 Python 3.12 或更高版本。')
    check(client.is_dir() and (not art or art.is_dir()),'输入目录不存在。')
    for src in (client,art):
        if src is not None:check(not output.is_relative_to(src),'请将报告保存在两个来源目录以外。')
    exe=HERE/NAME
    lines=(HERE/'SHA256.txt').read_text('ascii').splitlines()
    manifest={p:h for h,p in (s.split('  ',1) for s in lines)}
    for name in [NAME,'lab_copy.py','lab_runner.py','lab-base-70938.json']:
        check(sha(HERE/name)==manifest[name],'请重新解压离线审计包 '+name)
    check(not output.exists() and output.parent.is_dir(),'报告路径已存在或父目录不存在。')
    output.mkdir()
    temp=Path(tempfile.gettempdir()).resolve()
    token=uuid.uuid4().hex[:16]
    helper=uuid.uuid4().hex[:12]
    base=temp/('Octo56-'+token)
    scratch=temp/('Octo56-audit-'+helper)
    report=output/'audit.json'
    d=dict(work=str(base),token=token,scratch=str(scratch),ready=False,cleaned=False,
           passed=False,verified_after=False,scratch_cleaned=False,art=bool(art),exe_sha256=manifest[NAME])
    def record():
        report.write_text(json.dumps(d,ensure_ascii=False,indent=2),encoding='utf8')
    record()
    print('仅在临时目录创建隔离副本。报告目录',output,flush=True)
    base.mkdir()
    (base/'.owner').write_text(token,encoding='ascii')
    try:
        make(client,d,record)
        scratch.mkdir()
        (scratch/'.owner').write_text(helper,encoding='ascii')
        try:
            arguments=[exe,'--fixture',token]+(['--art',art] if art else [])
            print('开始安装、切换、回读与还原。详细进度见 trial.log。',flush=True)
            with (output/'trial.log').open('xb') as log:
                proc=subprocess.run(arguments,cwd=scratch,stdout=log,stderr=subprocess.STDOUT,
                                    creationflags=subprocess.CREATE_NO_WINDOW,timeout=10800)
            for f in scratch.glob('*.txt'):
                check(plain(f) and f.is_file(),'非普通报告文件')
                shutil.copyfile(f,output/f.name)
            proc.check_returncode()
            trial=(output/'trial.log').read_text(encoding='utf-8-sig')
            check('exact baseline' in trial and 'verified aliases=' in trial and '3-enUS verified ' in trial,'未完成全部切换。')
            verify(d)
            d['verified_after']=True
            d['passed']=True
            print('离线核验通过。原生 GetLocale 和官方 Play 仍待实机验证。')
        finally:
            record()
            check(scratch.parent==temp and scratch.name=='Octo56-audit-'+helper and plain(scratch) and
                  (scratch/'.owner').read_text(encoding='ascii')==helper and all(plain(f) and f.is_file() for f in scratch.iterdir()),'无法确认审计工作目录归属。')
            shutil.rmtree(scratch)
            d['scratch_cleaned']=not scratch.exists()
            record()
    except BaseException as ex:
        d['error']=str(ex)
        record()
        raise
    finally:
        clean(d,record)
        print('隔离副本已清理。报告已保留在',output)

def main():
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument('--client',type=Path,required=True,help='70938 prod20 原版或带可核对原始备份的目录。只读。')
    p.add_argument('--art',type=Path,help='可选的本地中文美术资源目录。只读。')
    p.add_argument('--output',type=Path,required=True,help='不存在的新报告目录，父目录须存在。')
    a=p.parse_args()
    audit(a.client.resolve(),a.art.resolve() if a.art else None,a.output.resolve())

if __name__=='__main__':main()
