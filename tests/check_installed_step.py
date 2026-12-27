"""Audit the installed seven-hole plate and its changed extrusion on GB A3."""
import argparse
import json
from pathlib import Path
import subprocess
import tempfile

from audit_installed import candidate, compare_source, digest, SOURCE
from check_drawing import require
from check_engineer import verify_product
from check_mixed import words, check_gb_frame
from check_slots import segments
from check_views import check_sheet
from check_window import side_edges
from repeat_steps import case_path


def check_labels(items):
    # Digit-only fragments are not unique across the six callouts.
    for x0,x1,y0,y1,expected in [
        (25,60,32,46,'2 x 4 贯穿 8 3'), (182,222,22,34,'4 贯穿 反面 8 3'),
        (279,305,32,46,'4 贯穿 8 4'), (25,60,162,177,'4 贯穿 10 3'),
        (25,60,190,200,'4 贯穿'), (285,304,165,174,'4 3')]:
        entries=sorted((round(b[1]),b[0],s) for s,b in items if x0<b[0]<x1 and y0<b[1]<y1)
        require([s for _,_,s in entries]==expected.split(),f'callout at {x0},{y0}')


def check_projection(solid,hidden,thickness):
    require(thickness in (8,12),'fixture thickness')
    left,right=361-2*thickness,361
    outline=[((left,y),(right,y)) for y in (55,155)]
    outline.extend(((x,55),(x,155)) for x in (left,right))
    require(side_edges(solid)==side_edges(outline),'thickness projection')
    # The front surface moves with the extrusion. Pilot walls overlap in projection.
    walls=[((left,y),(right,y)) for y in (75,83,127,135)]
    for x,depth,y,r in [(left,6,79,8),(left,8,79,8),(right,-6,79,8),
                         (left,6,131,10),(left,6,131,4)]:
        walls.append(((x+depth,y-r),(x+depth,y+r)))
        walls.extend(((x,v),(x+depth,v)) for v in (y-r,y+r))
    expected,actual=side_edges(walls),side_edges(hidden)
    require(expected==actual,f'side missing {sorted(expected-actual)[:5]}, extra {sorted(actual-expected)[:5]}')


def audit(stage,out,live=False):
    mode='engstepped'
    identifier,raw=case_path(out,stage.parent,mode)
    payload=(out/'result.json').read_bytes()
    data=json.loads(payload)
    require(identifier==data['runId'] and raw.read_bytes()==payload,'controller evidence')
    verify_product(data,mode,candidate(stage)[0])
    hashes={}
    with tempfile.TemporaryDirectory() as tmp:
        svg=Path(tmp)/'drawing.svg'
        for n,name,source in [(8,mode,SOURCE),(12,mode+'-12mm','thicker.pdf')]:
            pdf=out/(name+'.pdf')
            hashes[pdf.name]=digest(pdf)
            if live:
                compare_source(data['trial']['fixtureId'],source,pdf)
            check_sheet(pdf,'stepped',str(n))
            items=words(pdf)
            check_gb_frame(items)
            check_labels(items)
            subprocess.run(['pdftocairo','-svg',str(pdf),str(svg)],check=True)
            check_projection(segments(svg),segments(svg,dashed=True),n)
            require(digest(pdf)==hashes[pdf.name],'changed during audit')
            print('PASS installed seven-hole plate',n,'mm')
    return data,hashes


if __name__=='__main__':
    parser=argparse.ArgumentParser()
    parser.add_argument('stage',type=Path)
    parser.add_argument('out',type=Path)
    parser.add_argument('--live',action='store_true')
    audit(**vars(parser.parse_args()))
