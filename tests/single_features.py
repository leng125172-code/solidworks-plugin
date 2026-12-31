"""Emit measured feature JSON only after rechecking an installed single bore run."""
from hashlib import sha256
import json
from pathlib import Path
from check_drawing import require
from check_installed_h07 import audit, BY_MODE

# Independently match the fixture reader's diameter transitions and end
# depths against the source plate, not just the printed marks of the copy.
WALLS={
    'h08':'Taper 10>8@20',
    'h12':'ConicalShoulder 14>14@4/14>8@7/8>8@14',
}


def feature(data):
    mode=data['mode']
    site=mode[3:6]
    require(mode in BY_MODE and site in WALLS,'expected isolated H08 or H12')
    trial=data['trial']
    x,y,rim=map(int,trial[site+'Rim'].split(','))
    key=f'axis{x}_{y}'
    require([k for k in trial if k.startswith('axis')]==[key] and
            trial[key]==WALLS[site],'single measured axis')
    kind,sections=trial[key].split()
    walls=[]
    for section in sections.split('/'):
        diameters,end=section.split('@')
        a,b=map(float,diameters.split('>'))
        walls.append(dict(startMm=walls[-1]['endMm'] if walls else 0,
                          endMm=float(end),diameterInMm=a,diameterOutMm=b))
    saved=site+'Saved'
    require(all(trial[saved+k]==trial[site+"Work"+k] for k in ("Marks","Face","Remaining","Segments")),
            "reopened profile changed")
    remaining=float(trial[saved+'Remaining'])
    count=int(trial[saved+'Segments'])
    # HoleProfile.Walls excludes the tip. The controller independently
    # verifies its end, angle and the remaining stock on reopening.
    if count==len(walls)+1 and kind=='ConicalShoulder':
        last=walls[-1]
        walls.append(dict(startMm=last['endMm'],endMm=round(20-remaining,6),
                          diameterInMm=last['diameterOutMm'],diameterOutMm=0))
    require(all(w['startMm']<w['endMm'] for w in walls) and len(walls)==count and walls[0]['diameterInMm']==rim and
            abs(walls[-1]['endMm']+remaining-20)<1e-6,'wall and stock mismatch')
    return dict(id=trial[site+'Bound'],type=kind,view='main',face=trial[saved+'Face'],
                xMm=x,yMm=y,walls=walls,remainingMm=remaining,through=remaining==0,
                semantics='plain',marks=trial[saved+'Marks'],quantity=1)


def report(out):
    stage=out.parent.parent
    raw=(out/'result.json').read_bytes()
    audit(stage,out)
    require(raw==(out/'result.json').read_bytes(),'run changed during audit')
    data=json.loads(raw)
    trial=data['trial']
    return dict(runId=data['runId'],mode=data['mode'],entry=trial['entryPoint'],
                revision=data['revision'],dllSha256=data['engineerHash'].lower(),
                probeSha256=data['probeHash'].lower(),resultSha256=sha256(raw).hexdigest(),
                files={name:trial[field] for name,field in BY_MODE[data['mode']].items()},
                features=[feature(data)])


if __name__=='__main__':
    import argparse
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('run',type=Path)
    args=parser.parse_args()
    print(json.dumps(report(args.run),ensure_ascii=False,indent=2,allow_nan=False))
