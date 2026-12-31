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
from h13_callouts import check_all
from h13_threads import check_threads, pdf_words


def side(a, b, p):
    return (b[0]-a[0])*(p[1]-a[1]) - (b[1]-a[1])*(p[0]-a[0])


def leader_map(lines, boxes):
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
    return leaders


def check_leaders(lines, boxes):
    return len(leader_map(lines, boxes))


def verify_pdf(pdf, trial, *, threads=False, callouts=False):
    raw = pdf.read_bytes()
    require(sha256(raw).hexdigest()==trial['h13PdfSha256'], 'PDF digest mismatch')
    svg = subprocess.run(['pdftocairo','-svg','-','-'], input=raw, stdout=subprocess.PIPE,
                         check=True, timeout=30).stdout
    lines = list(segments(BytesIO(svg)))
    leaders = leader_map(lines, trial['h13ViewBoxesMm'])
    if threads or callouts:
        words = pdf_words(raw)
        check_threads(leaders, lines, words)
        if callouts:
            check_all(leaders, lines, words)
    return len(leaders)


def verify_run(directory, *, threads=False, callouts=False):
    trial = json.loads((directory/'result.json').read_bytes())['trial']
    require(re.fullmatch('[0-9a-f]{32}',trial['fixtureId']), 'fixture')
    pdf = directory/trial['fixtureId']/'demo-复核/demo-复核.pdf'
    return verify_pdf(pdf,trial,threads=threads,callouts=callouts)


if __name__=='__main__':
    import argparse
    args=argparse.ArgumentParser(description=__doc__)
    args.add_argument('directory',type=Path)
    args.add_argument('--threads',action='store_true',help='check H10 single thread row and H11 thread and pilot rows')
    args.add_argument('--callouts',action='store_true',help='check all twelve H13 callouts including vector symbols')
    options=args.parse_args()
    print(verify_run(options.directory,threads=options.threads,callouts=options.callouts), 'exterior leaders checked')
    if options.callouts:
        print('H01-H12 printed symbols, wording and row order checked')
    if options.threads:
        print('H10 through and H11 blind thread callouts checked in delivered PDF')
