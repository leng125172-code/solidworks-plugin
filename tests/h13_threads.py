"""Check the actual two tap callouts at their native leader shelves on H13."""
import re
from xml.etree import ElementTree as ET
import subprocess

from check_drawing import require
from h13_callouts import check_rows, shelf


def pdf_words(raw):
    # Use the same hashed bytes as the vector check. Text positions are
    # measured in mm, down from the top of the printed page.
    xml = subprocess.run(['pdftotext', '-bbox', '-', '-'], input=raw,
                         stdout=subprocess.PIPE, check=True, timeout=30).stdout
    page, = ET.fromstring(xml).findall('.//{*}page')
    return [(node.text or '', tuple(float(node.get(k))*25.4/72
                                    for k in ('xMin','yMin','xMax','yMax')))
            for node in page.findall('.//{*}word')]


def check_threads(leaders, lines, words, *, thread_format='p0'):
    # P0 requires actual vector depth and diameter symbols even for a
    # threads-only audit. The two depths cannot be verified from text alone.
    if thread_format=='p0':
        for site in ('H10','H11'):
            check_rows(site,leaders[site][1],lines,words)
        return
    require(thread_format=='legacy','unknown H13 thread format')
    # Preserve the text-only audit for archived pre-P0 evidence. The full
    # historical audit additionally calls check_all(...,thread_format='legacy').
    for site, extent, drill in (
        ('H10', '贯穿', '贯穿'),
        ('H11', '12', '16钻尖118°'),
    ):
        _, elbow = leaders[site]
        left, right = shelf(site,elbow,lines,thread_format)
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
