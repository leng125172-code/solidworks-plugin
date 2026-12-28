"""Verify the two-line note in the GB A3 drawing trial, separately from CAD."""
from pathlib import Path
import json
import re
import subprocess
import sys

from check_drawing import check, require
from check_mixed import words, check_gb_frame
from check_overlap_pdf import check as check_overlap, overlap
from offline_host import host_alias


def check_title(path, expected_hit):
    items = words(path)
    check_gb_frame(items)
    # Poppler measures from the top left, the test template from bottom left.
    title = (230, 297-66, 410, 297-10)
    boxes = []
    for label in ("10", "贯穿", "TEST-THRU"):
        found = [box for name, box in items if name == label]
        require(len(found) == 1, "missing or ambiguous hole text " + label)
        boxes.extend(found)
    for left, top, right, bottom in boxes:
        require(10 < left < right < 410 and 10 < top < bottom < 287, "frame")
    depths = [min(overlap(b, title)) for b in boxes]
    if expected_hit:
        require(max(depths) > 0, "initial intrusion")
    else:
        require(max(depths) <= -.75, "title clearance")
    print(path.name, "signed overlap in mm", [round(d, 3) for d in depths])


def fetch(report):
    data = json.loads(report.read_text(encoding='utf-8-sig'))
    check(data)
    trial = data['trial']
    require(trial['sheetMm']=='420x297' and trial.get('titleAvoidance')=='detected-and-placed',
            'GB A3 title trial')
    require(trial.get('leaderZone') == 'line-only-detected', 'native leader crossing outside text')
    fixture = trial['fixtureId']
    require(re.fullmatch('[0-9a-f]{32}', fixture), 'fixture')
    dest = Path(__file__).resolve().parents[1]/'reports'/'title'/fixture
    dest.mkdir(parents=True, exist_ok=True)
    for name, hit in [('half',False),('overlap',True),('resolved',False),
                      ('title-hit',True),('title-clear',False)]:
        path = dest/(name+'.pdf')
        remote = f'{host_alias()}:AppData/Local/SWOffline/fixtures/{fixture}/{path.name}'
        subprocess.run(['scp','-q','-o','BatchMode=yes',remote,str(path)], check=True)
        (check_title if name.startswith('title-') else check_overlap)(path,hit)


if __name__ == '__main__':
    fetch(Path(sys.argv[1]))
