from lab_tools import *
def copy(folder):
    with stage('donor') as (tmp,m):
        root=fixture()
        m['temporary_donor']=str(root.parent/'donor')
        exe=build(tmp,m,src/'LabDonor.cs',resources=False)
        m['verified']=run(tmp,[exe,root,folder])
        print(m['verified'])
if __name__=='__main__':copy(Path(sys.argv[1]).resolve())
