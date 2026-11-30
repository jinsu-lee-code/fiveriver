import asyncio, edge_tts, itertools, os, sys
OUT=sys.argv[1]
voices=['ko-KR-InJoonNeural','ko-KR-HyunsuMultilingualNeural']
texts={'manse':'만세!','manse2':'만세에!','manse3':'마안세에!','wa':'와아아아!','wa2':'우와아아!','dolgyeok':'돌격!','apuro':'앞으로!'}
pitches=['-28Hz','-18Hz','-8Hz','+2Hz']
rates=['+0%','+15%','-10%']
async def one(v,k,t,p,r,i):
    fn=os.path.join(OUT,f'{k}_{i:02d}.mp3')
    if os.path.exists(fn): return
    await edge_tts.Communicate(t,v,rate=r,pitch=p,volume='+30%').save(fn)
async def main():
    jobs=[];i=0
    for k,t in texts.items():
        n=0
        for v,p,r in itertools.product(voices,pitches,rates):
            if k in('dolgyeok','apuro') and n>=6: break
            if k.startswith('wa') and n>=10: break
            jobs.append(one(v,k,t,p,r,n)); n+=1
    for c in range(0,len(jobs),8): await asyncio.gather(*jobs[c:c+8])
asyncio.run(main())
