"""Compare a reviewed seven-hole plate with a second menu run after a manual edit."""
import argparse
import hashlib
import json
from pathlib import Path
import subprocess
import tempfile

from check_drawing import require
from check_engineer import verify_product
from check_holes import check_sheet
from check_mixed import words
from offline_host import host_alias


def compare_positions(first,second):
    def fixed(items):
        # Coordinates relative to the upper left of this GB A3 sheet.
        # Exclude the newly created group note, whose placement can change.
        labels={'0','20','25','30','35','40','45','50','80','8','5'}
        entries=sorted((text,box) for text,box in items
                       if text in labels and 15<box[0]<405 and 20<box[1]<210)
        require(len(entries)==18 and sum(text=='80' for text,_ in entries)==1,'existing dimensions')
        return entries
    for (label,old),(new_label,new) in zip(fixed(first),fixed(second)):
        require(label==new_label,'dimension label')
        # The native annotation moved down 6 mm. Validate its printed text as well.
        dy=6 if label=='80' else 0
        require(all(abs(b-a-delta)<.05 for a,b,delta in zip(old,new,(0,dy,0,dy))),
                'printed position '+label)


def verify(folder,fetch):
    data=json.loads((folder/'result.json').read_bytes())
    digest=hashlib.sha256((folder.parents[1]/'SWPlateAssistant.dll').read_bytes()).hexdigest().upper()
    verify_product(data,'engrepeat',digest)
    fixture=data['trial']['fixtureId']
    if fetch:
        require(host_alias()=='win10','Win10 only')
        with tempfile.TemporaryDirectory(dir=folder) as tmp:
            for name,sub in [('first',''),('repaired','repeat/')]:
                remote=f'win10:AppData/Local/SWOffline/fixtures/{fixture}/{sub}demo-复核/demo-复核.pdf'
                subprocess.run(['scp','-q','-o','BatchMode=yes',remote,Path(tmp)/(name+'.pdf')],check=True)
            for path in Path(tmp).glob('*.pdf'):
                path.replace(folder/path.name)
    first,second=folder/'first.pdf',folder/'repaired.pdf'
    for path in (first,second):
        check_sheet(path,existing=True)
    compare_positions(words(first),words(second))
    print('PASS: manual shift retained, 17 other positions preserved and six-hole callout restored')


if __name__=='__main__':
    parser=argparse.ArgumentParser()
    parser.add_argument('folder',type=Path)
    parser.add_argument('--fetch',action='store_true')
    args=parser.parse_args()
    verify(args.folder,args.fetch)
