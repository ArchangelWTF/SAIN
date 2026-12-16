"""Summarize measured Unity frames and exclusive times from a DEV registry capture."""
import csv
import json
from collections import defaultdict
from datetime import datetime, timedelta, timezone
from pathlib import Path
from statistics import median

def timestamp(value):
    return datetime.fromisoformat(value.replace('Z','+00:00')).timestamp()

def frames_summary(rows):
    if not rows:return None
    ms=sorted(float(r['deltaSeconds'])*1000 for r in rows)
    return dict(frames=len(ms),medianMs=round(median(ms),3),p95Ms=round(ms[int((len(ms)-1)*.95)],3),
                maxMs=round(ms[-1],3),over16ms=sum(v>1000/60 for v in ms))

def costs_summary(rows):
    by=defaultdict(lambda:[0,0.,0.,0])
    for r in rows:
        a=by[r['method']];freq=int(r['frequency']);a[0]+=int(r['calls']);a[1]+=int(r['selfTicks'])*1000/freq
        a[2]=max(a[2],int(r['maxSelfTicks'])*1000/freq);a[3]+=int(r['selfBytes'])
    return {k:dict(calls=v[0],exclusiveMs=round(v[1],4),maxCallMs=round(v[2],4),bytes=v[3],
                   meanUs=round(v[1]*1000/v[0],3)) for k,v in sorted(by.items(),key=lambda x:-x[1][1])}

def capture(folder):
    with (folder/'performance-frames.csv').open() as f: frames=list(csv.DictReader(f))
    with (folder/'method-costs.csv').open() as f: costs=list(csv.DictReader(f))
    journal=[json.loads(line) for line in (folder/'lot35.jsonl').read_text(encoding='utf-8-sig').splitlines()]
    result=json.loads((folder/'result.json').read_text(encoding='utf-8-sig'))
    scope={}
    for name,pred in [('load',lambda r:r['phase']=='load'),('first120',lambda r:r['phase']=='play' and int(r['second'])<120),('play',lambda r:r['phase']=='play')]:
        fs=[r for r in frames if pred(r)]
        scope[name]=dict(frames=frames_summary(fs),methods=costs_summary(r for r in costs if pred(r)),seconds=1+max((int(r['second']) for r in fs),default=-1))
    epochTicks=621355968000000000
    windows=[]
    for pair in (r for r in journal if r['kind']=='pair' and r['data']['variant'] in ('repeated-opening','registry-opening')):
        sight=next((r for r in journal if r['episode']==pair['episode'] and r['kind']=='bot' and r['id']==pair['id'] and
            r['data'].get('target')==pair['data']['hostile'] and r['data'].get('visible') and r['data'].get('owner')=='combat'),None)
        if not sight:continue
        point=timestamp(sight['utc'])
        selection=[r for r in frames if point-1 <= (int(r['utcTicks'])-epochTicks)/1e7 < point+2]
        sec={int(r['second']) for r in selection}
        windows.append(dict(episode=pair['episode'],actor=pair['id'],seen=sight['utc'],frames=frames_summary(selection),
            methods=costs_summary(r for r in costs if r['phase']=='play' and int(r['second']) in sec)))
    near=[]
    for name,start,end,expected in [('near',4,8.8,True),('far',13,18.8,False),('near-again',23,32,True)]:
        rows=[r['data'] for r in journal if r['kind']=='registry-distance' and start<=r['data']['elapsed']<=end]
        near.append(dict(name=name,count=len(rows),passAll=bool(rows) and all(r['ai']==expected and r['human'] and ((r['tracked']<r['threshold'])==expected) for r in rows)))
    return dict(run=folder.name,session=result['session'],mvid=result['sainMvid'],scope=scope,encounters=windows,
        distance=near,settings=next((r['data'] for r in journal if r['kind']=='runtime-diagnostics'),None),
        actions=[r for r in journal if r['kind'] in {'primary-noop','primary-return-request','primary-return-complete',
             'late-link-added','late-link-indexed','live-leaf-path-check','late-link-closed','external-loot-exposed','external-loot-withdrawn','external-loot-resumed'}])
