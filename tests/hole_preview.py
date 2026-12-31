"""Separate zoom pages for the validated A3 and A4 fixtures only."""
from pathlib import Path
import subprocess
import tempfile


def preview(source):
    target=source.with_name(source.stem+'-review.pdf')
    # Each box is measured from top left in sheet mm. Keep the original
    # page first. Enlargements are for screen review only.
    paper_width=1190.55
    boxes=[(32,21,263,192),(322,20,65,140),(316,156,74,73)]
    if source.name in ("engstepped.pdf","engstepped-12mm.pdf"):
        # Include both far leaders and the existing overall width.
        boxes[0]=(22,12,286,200)
        boxes.extend([(23,22,285,74),(23,114,285,91),(172,23,50,72)])
    if source.name in ("window-R4.pdf","window-R5.pdf"):
        boxes[0]=(16,18,293,192)
        # Existing drawings center the ISO at 340 mm, new ones at 353 mm.
        boxes[2]=(310,156,77,73)
    if source.name in ("a4auto.pdf","a4part.pdf","engload.pdf"):
        paper_width=595.276
        boxes=[(11,22,155,128),(166,24,33,92),(103,156,67,73),
               (11,48,72,58),(40,126,66,24),(143,46,25,70)]
    # Only the ordinary seven-hole fixture has these note and ordinate bands.
    if source.name in ("holes.pdf","engholes.pdf"):
        boxes.extend([(34,49,114,82),(78,148,109,46),(238,46,52,116)])
    with tempfile.TemporaryDirectory(dir=source.parent) as folder:
        pages=[]
        for index,(x,y,w,h) in enumerate(boxes):
            k=72/25.4
            # Fit the clipped vector page on a same sheet size.
            # Keeping a single page width also works with continuous scrolling.
            fitted=Path(folder)/f'fit-{index}.pdf'
            scale=min((paper_width-40)/(w*k),801.89/(h*k))
            dx=(paper_width-w*k*scale)/2
            dy=(841.89-h*k*scale)/2
            subprocess.run(['gs','-q','-dSAFER','-dBATCH','-dNOPAUSE','-sDEVICE=pdfwrite',
                '-dFIXEDMEDIA','-dAutoRotatePages=/None',f'-dDEVICEWIDTHPOINTS={paper_width}',
                '-dDEVICEHEIGHTPOINTS=841.89','-sOutputFile='+str(fitted),
                '-c',f'<</BeginPage {{pop {dx} {dy} translate {scale} {scale} scale 0 0 {w*k} {h*k} rectclip {-x*k} {-(297-y-h)*k} translate}}>> setpagedevice',
                '-f',str(source.resolve())],check=True)
            pages.append(fitted)
        combined=Path(folder)/'review.pdf'
        subprocess.run(['pdfunite',source,*pages,combined],check=True)
        combined.replace(target)
    return target
