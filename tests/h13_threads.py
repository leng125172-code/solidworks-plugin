"""Check the actual two tap callouts at their native leader shelves on H13."""
import re
from math import dist
from xml.etree import ElementTree as ET
import subprocess

from check_drawing import require


def pdf_words(raw):
    # Use the same hashed bytes as the vector check. Text positions are
    # measured in mm, down from the top of the printed page.
    xml = subprocess.run(['pdftotext', '-bbox', '-', '-'], input=raw,
                         stdout=subprocess.PIPE, check=True, timeout=30).stdout
    page, = ET.fromstring(xml).findall('.//{*}page')
    return [(node.text or '', tuple(float(node.get(k))*25.4/72
                                    for k in ('xMin','yMin','xMax','yMax')))
            for node in page.findall('.//{*}word')]


def check_threads(leaders, lines, words):
    # Poppler reports the diameter and depth glyphs as vectors on this
    # installation. Check text order here, and linked dimensions in CAD.
    for site, extent, drill in (
        ('H10', '贯穿', '贯穿'),
        ('H11', '12', '16钻尖118°'),
    ):
        _, elbow = leaders[site]
        shelves = [(min(a[0], b[0]), max(a[0], b[0])) for a,b in lines
                   if abs(a[1]-b[1]) < .05 and abs(a[0]-b[0]) > 10
                   and min(dist(elbow,a),dist(elbow,b)) < .1]
        require(len(shelves)==1, site+' missing or ambiguous shelf')
        left, right = shelves[0]
        rows = [[], []]
        for text,(x0,y0,x1,y1) in words:
            if not left <= (x0+x1)/2 <= right:
                continue
            dy = (y0+y1)/2 - elbow[1]
            if abs(dy) <= 5:
                require(abs(dy) > .25, site+' text centred on shelf')
                rows[int(dy>0)].append((x0,text))
        def line(row):
            return ''.join(t for _, t in sorted(row)).replace('完全贯穿','贯穿').replace('×','X').replace('–','-')
        require(line(rows[0])=='M10X1.5-6H'+extent, site+' thread above shelf')
        require(re.fullmatch('底孔8[.]50*'+drill, line(rows[1])), site+' pilot below shelf')
