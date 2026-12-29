from lab_tools import *
def test():
    with stage('video') as (tmp,m):
        exe=build(tmp,m,src/'LabVideos.cs',resources=False)
        m['result']=run(tmp,[exe,fixture(),fixture().parent/'donor']).splitlines()
        m['negatives']=14*len(m['result'])
        check(len(m['result'])==13 and all(s.startswith('verified') and s.endswith('14 rejects') for s in m['result']),'video samples')
        print('videos',len(m['result']),'rejections',m['negatives'])
if __name__=='__main__':test()
