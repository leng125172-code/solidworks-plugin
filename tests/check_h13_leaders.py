"""Read native 1:1 H13 PDF vectors in memory. Never export or adjust a drawing."""
from hashlib import sha256
from io import BytesIO
from itertools import combinations
import json
from math import dist
from pathlib import Path
import re
import subprocess

from check_drawing import require
from check_slots import segments
from h13_proof import AXES, right_column


def side(a, b, p):
    return (b[0]-a[0])*(p[1]-a[1]) - (b[1]-a[1])*(p[0]-a[0])


def check_leaders(lines, boxes):
    right_column(boxes)
    left, bottom, _, _ = map(float, boxes.split('/')[0].split(','))
    # Hidden lines, glyph strokes and the chords through the hole are not
    # the exterior leader. Even the largest rim on this plate is only 15 mm.
    long_lines = [(a, b) for a, b in lines if dist(a, b) > 16]
    leaders = {}
    for i, (xy, shape) in enumerate(AXES.items(), 1):
        name = f'H{i:02}'
        x, y = map(float, xy.split('_'))
        centre = (left+x, 297-bottom-y)
        radius = float(shape.split()[1].split('>')[0])/2
        hits = []
        for a, b in long_lines:
            if dist(a, centre) > dist(b, centre):
                a, b = b, a
            # Poppler converts PDF points to mm. Allow 0.2 mm for the rounded
            # rim attachment and verify the extended shaft passes the centre.
            if abs(dist(a, centre)-radius) > .2 or abs(side(a,b,centre))/dist(a,b) > .2:
                continue
            if (a[0]-centre[0])*(b[0]-a[0])+(a[1]-centre[1])*(b[1]-a[1]) > 0:
                hits.append((a, b))
        require(len(hits)==1, f'{name}: expected one measurable exterior leader, found {len(hits)}')
        leaders[name] = hits[0]
    for (first, (a,b)), (second, (c,d)) in combinations(leaders.items(), 2):
        # Proper interior crossing. The add-in also checks minimum clearance
        # and text. This check is intentionally limited to PDF leader shafts.
        crossed = side(a,b,c)*side(a,b,d)<0 and side(c,d,a)*side(c,d,b)<0
        require(not crossed, f'{first}/{second}: crossing PDF leaders')
    return len(leaders)


def verify_pdf(pdf, trial):
    raw = pdf.read_bytes()
    require(sha256(raw).hexdigest()==trial['h13PdfSha256'], 'PDF digest mismatch')
    svg = subprocess.run(['pdftocairo','-svg','-','-'], input=raw, stdout=subprocess.PIPE,
                         check=True, timeout=30).stdout
    return check_leaders(segments(BytesIO(svg)),trial['h13ViewBoxesMm'])


def verify_run(directory):
    trial = json.loads((directory/'result.json').read_bytes())['trial']
    require(re.fullmatch('[0-9a-f]{32}',trial['fixtureId']), 'fixture')
    pdf = directory/trial['fixtureId']/'demo-复核/demo-复核.pdf'
    return verify_pdf(pdf,trial)


if __name__=='__main__':
    import sys
    print(verify_run(Path(sys.argv[1])), 'exterior leaders checked')
