"""Separate zoom pages for the validated A3 and A4 fixtures only."""
from pathlib import Path
import subprocess
import tempfile


def preview(source):
    target=source.with_name(source.stem+'-review.pdf')
    # Each box is measured from top left in sheet mm. Keep the original
    # page first and crop vector content without resizing dimensions.
    boxes=[(32,21,263,192),(322,20,65,140),(316,156,74,73)]
    if source.name in ("window-R4.pdf","window-R5.pdf"):
        boxes[0]=(16,18,293,192)
    if source.name in ("a4part.pdf","engload.pdf"):
        boxes=[(11,22,155,128),(166,24,33,92),(103,156,67,73),
               (11,48,72,58),(40,126,66,24),(143,46,25,70)]
    # Only the ordinary seven-hole fixture has these note and ordinate bands.
    if source.name in ("holes.pdf","engholes.pdf"):
        boxes.extend([(34,49,114,82),(78,148,109,46),(238,46,52,116)])
    with tempfile.TemporaryDirectory(dir=source.parent) as folder:
        pages=[]
        for index,(x,y,w,h) in enumerate(boxes):
            page=Path(folder)/f'{index}.pdf'
            pages.append(page)
            k=72/25.4
            subprocess.run(['gs','-q','-dSAFER','-dBATCH','-dNOPAUSE','-sDEVICE=pdfwrite',
                '-dFIXEDMEDIA','-dAutoRotatePages=/None',f'-dDEVICEWIDTHPOINTS={round(w*k)}',
                f'-dDEVICEHEIGHTPOINTS={round(h*k)}','-sOutputFile='+str(page),
                '-c',f'<</PageOffset [{-x*k} {-(297-y-h)*k}]>> setpagedevice',
                '-f',str(source.resolve())],check=True)
        combined=Path(folder)/'review.pdf'
        subprocess.run(['pdfunite',source,*pages,combined],check=True)
        combined.replace(target)
    return target
