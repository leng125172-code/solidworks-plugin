"""Contract tests with scalar inputs and isolated glyphs. No generated sheet or native acceptance."""
from hashlib import sha256
import math
import unittest

from check_finish import FINISH_MODES, check_print, verify_delivery
from test_h13_callouts import dia


# Independent expected receipts for both paths through each case.
EXAMPLES={
    'raisedstep':('STEP','12/20','HV'),
    'raisedboss':('BOSS','12/33/20/Ø24','HHVD'),
    'raisedrib':('RIB','14/4/18','HVV'),
    'eqbevel':('LEGS','3/3','VH'),
    'difbevel':('LEGS','6/3','VH'),
    'outerround':('OUTER','R6','R'),
    'innerround':('INNER','20/12/R5','VHR'),
    'angley':('ANGLE_Y','6/26.5651°','VA'),
    'anglez':('ANGLE_Z','3/63.4349°','HA'),
}


CHANNELS={'deepchannel':('P05','4','XZ','396,396','X+','Ø4/8/20'),
          'crosschannel':('P06','5','XY','540,540,540,540','X+/Y+','Ø4/8/20/Ø6/33/8')}


def receipt(mode):
    drawing=mode.endswith('drawing')
    site=mode[3:-7] if drawing else mode[3:-4]
    if site in CHANNELS:
        model,count,plane,areas,entry,marks=CHANNELS[site]
        design='plain-through'
    else:
        design,marks,_=EXAMPLES[site]
    fields=dict(Geometry='verified',Design=design,Reopened='4',Source='unchanged',ReviewButton='available',
                Delivery='SLDDRW+PDF',Formats='default',SheetMm='420x297',DatumPrompt='verified',SavePrompt='verified')
    hashes=['partHash',site+'DrawingSha256',site+'PdfSha256']
    if drawing:
        fields.update(Input='unchanged',Initial='1/0/0',KeptWidth='66',Repeat='unchanged',OpenLock='absent')
        hashes.append(site+'InputSha256')
    for phase in ('Work','Saved'):
        fields.update({phase+k:v for k,v in dict(Views='4',Scale='1:1',Marks='66/40/16/'+marks,
                                                  Section='A/1',References='verified').items()})
    trial=dict(stage='passed',entryPoint='SLDDRW' if drawing else 'SLDPRT',draftPair='saved',
               commandIds='51,52,53',fixtureId='c'*32)
    if site in CHANNELS:
        trial['channelModel']=model
        fields['Reopened']=count
        for phase in ('Work','Saved'):
            fields.update({phase+k:v for k,v in dict(Views=count,Section='A/'+str(len(areas.split(','))),
                SectionPlane=plane,AreasMm2=areas,Entry=entry,Cut='axis').items()})
    trial.update({site+k:v for k,v in fields.items()})
    trial.update({key:sha256(key.encode()).hexdigest() for key in hashes})
    return {'mode':mode,'runId':'a'*32,'commandIds':'51,52,53','probeHash':'B'*64,
            'inputPolicy':'dedicated-win10','detachedAt':'2027-01-01T00:00:00+08:00','closeMethod':'WM_CLOSE',
            'moduleBeforeLoad':False,'templateHash':'C'*64,site+'FilesVerified':True,'trial':trial}


H,V,O=(1,0),(0,-1),(.6,.8)
PT=72/25.4


def ring(origin,axis,offset=-2.3):
    u,v=axis
    def pt(x,y):
        return origin[0]+PT*(u*x-v*y),origin[1]+PT*(v*x+u*y)
    return [(pt(*a),pt(*b)) for a,b in dia(offset,-1.5)]


def origins(items):
    return [(x,b-3) for _,(x,_,_,b),_ in items]


def radius_marks(site):
    # Scalar section controls, origin at the printed 16/40 reference corner.
    inner=site=='innerround'
    x0,y0=410-8*PT,290-20*PT
    def xy(z,y):
        return x0+z*PT,y0+(40-y)*PT
    if inner:
        c=xy(21,15)
        ends=[(xy(16,0),xy(16,15)),(xy(21,20),xy(28,20))]
        r=-5
    else:
        c=xy(10,6)
        ends=[(xy(16,40),xy(16,6)),(xy(0,0),xy(10,0))]
        r=6
    def at(t):
        return c[0]+r*PT*math.cos(t),c[1]+r*PT*math.sin(t)
    path=[at(i*math.pi/32) for i in range(17)]
    tip=path[8]
    # Horizontal elbow, with a native triangular arrow.
    def to(u,v):
        return tuple(a+PT*b/math.sqrt(2) for a,b in zip(tip,(u-v,u+v)))
    a,b=to(4.1,.5),to(4.1,-.5)
    elbow=to(24,0)
    o=elbow[0]+PT,elbow[1]-PT
    shelf=elbow[0]+7*PT,elbow[1]
    label=('R'+str(abs(r)),(o[0],o[1]-12,o[0]+14,o[1]+3),H)
    strokes=[((x0,205),(x0+16*PT,205))]+ends+list(zip(path,path[1:]))
    return label,strokes+[(tip,a),(a,b),(b,tip),(tip,elbow),(elbow,shelf)]


def tokens(site,w=420):
    x=(w-60)*PT
    items=[('66',(220,140,230,155),H),('40',(300,285,315,295),V),('16',(405,190,415,205),H),
           ('A',(220,70,225,82),H),('A',(220,220,225,232),H),('A-A',(395,120,410,132),H)]
    _,marks,directions=EXAMPLES[site]
    for i,(text,axis) in enumerate(zip(marks.split('/'),directions)):
        items.append((text.removeprefix('Ø'),(400,270+30*i,435,285+30*i),dict(V=V,H=H,R=O,A=O,D=H)[axis]))
    lines=[((225-33*PT,155),(225+33*PT,155)),((315,290-20*PT),(315,290+20*PT))]
    if site in ('outerround','innerround'):
        items[-1],detail=radius_marks(site)
        lines+=detail
    if site=='raisedboss':
        lines+=ring(origins(items)[-1],H)
    title=[('比例',(x,710,x+15,725),H),('1 : 1',(x+1,740,x+14,752),H)]
    return items,lines,title


class FinishMenu(unittest.TestCase):
    def test_both_entries(self):
        self.assertEqual(set(FINISH_MODES),{'eng'+site+entry for site in (*EXAMPLES,*CHANNELS) for entry in ('part','drawing')})
        for mode in FINISH_MODES:
            row=receipt(mode)
            site=mode[3:].removesuffix('part').removesuffix('drawing')
            verify_delivery(row,mode)
            for key in row['trial']:
                with self.subTest(mode=mode,missing=key),self.assertRaises(ValueError):
                    verify_delivery(dict(row,trial={k:v for k,v in row['trial'].items() if k!=key}),mode)
            for key,value in dict(Design='guessed',Geometry='unknown',SavedScale='2:1',SavedMarks='66/40/16',
                                  WorkReferences='missing',WorkSection='B/1',SavedViews='3',Source='changed',
                                  KeptWidth='90',SheetMm='297x420',Input='changed',Repeat='duplicate',
                                  PdfSha256=row['trial']['partHash'],DrawingSha256='0'*64).items():
                with self.subTest(mode=mode,key=key),self.assertRaises(ValueError):
                    verify_delivery(dict(row,trial={**row['trial'],site+key:value}),mode)
            for key,value in {'beforeRegister':0,'failedAt':'review','moduleBeforeLoad':True,'inputChanged':False,
                              'inputPolicy':'win11','r3frontFilesVerified':True,'otherFilesVerified':True,
                              'closeMethod':'killed','runId':row['trial']['fixtureId']}.items():
                with self.subTest(mode=mode,key=key),self.assertRaises(ValueError):
                    verify_delivery({**row,key:value},mode)
            for other in set(FINISH_MODES)-{mode}:
                with self.assertRaises(ValueError):
                    verify_delivery(dict(row,trial=receipt(other)['trial']),mode)

    def test_channel_direction_and_material(self):
        for site in CHANNELS:
            for source in ('part','drawing'):
                mode='eng'+site+source
                row=receipt(mode)
                for phase in ('Work','Saved'):
                    for k,v in dict(Entry='X-',Cut='offset',SectionPlane='YZ',AreasMm2='792',
                                    Marks='66/40/16/Ø4/8',Section='A/1').items():
                        with self.subTest(mode=mode,phase=phase,field=k),self.assertRaises(ValueError):
                            verify_delivery(dict(row,trial={**row['trial'],site+phase+k:v}),mode)
                with self.assertRaises(ValueError):
                    verify_delivery(dict(row,trial={**row['trial'],'channelModel':'P08'}),mode)

    def test_expected_axes_and_counts(self):
        for site in EXAMPLES:
            rows,lines,title=tokens(site)
            def check(items):
                check_print(items+title,lines,'1:1','eng'+site+'part','420x297',420*PT,297*PT,origins(items+title))
            check(rows)
            for i,(text,box,direction) in enumerate(rows):
                bad=[[],[rows[i]]*2,[('6' if text!='6' else '3',box,direction)]]
                if text.isdigit() and text!='24':
                    bad.append([(text,box,H if direction==V else V)])
                for replacement in bad:
                    with self.subTest(site=site,index=i,replacement=replacement),self.assertRaises(ValueError):
                        check(rows[:i]+replacement+rows[i+1:])
            for other in set(EXAMPLES)-{site}:
                with self.assertRaises(ValueError):
                    check(tokens(other)[0])

    def test_boss_diameter_and_positions(self):
        for mode in ('engraisedbosspart','engraisedbossdrawing'):
            rows,lines,title=tokens('raisedboss')
            origin=origins(rows)[-1]
            def check(items,sign):
                check_print(items+title,lines[:2]+sign,'1:1',mode,'420x297',420*PT,297*PT,origins(items+title))
            for axis in (H,V,O):
                items=rows[:-1]+[('24',rows[-1][1],axis)]
                sign=ring(origin,axis)
                check(items,sign)
                for bad in ([],sign[1:],sign[:-1],sign+sign,sign+ring(origin,axis,-5.8),ring(origin,axis,-4)):
                    with self.subTest(mode=mode,axis=axis,strokes=len(bad)),self.assertRaises(ValueError):
                        check(items,bad)
            for text in ('Ø24','R24','24贯穿','Ø','D24'):
                with self.subTest(mode=mode,text=text),self.assertRaises(ValueError):
                    check(rows[:-1]+[(text,rows[-1][1],H)],[])
            swapped=[({'33':'20','20':'33'}.get(t,t),box,axis) for t,box,axis in rows]
            with self.assertRaises(ValueError):
                check(swapped,lines[2:])
            data=receipt(mode)
            for phase in ('Work','Saved'):
                for key,value in (('References','missing'),('Marks','66/40/16/12/33/20/24'),
                                  ('Marks','66/40/16/12/20/33/Ø24'),('Marks','66/40/16/28/33/20/Ø24')):
                    with self.subTest(mode=mode,phase=phase,value=value),self.assertRaises(ValueError):
                        verify_delivery(dict(data,trial={**data['trial'],'raisedboss'+phase+key:value}),mode)

    def test_radius_requires_quarter_arc_and_leader(self):
        for site in ('outerround','innerround'):
            rows,lines,title=tokens(site)
            for source in ('part','drawing'):
                mode='eng'+site+source
                def check(strokes,items=rows,pens=None):
                    check_print(items+title,strokes,'1:1',mode,'420x297',420*PT,297*PT,origins(items+title),pens)
                check(lines)
                check([(b,a) for a,b in reversed(lines)])
                hatch=(lines[6][0],lines[19][1])
                check(lines+[hatch],pens=[.71]*len(lines)+[.51])
                with self.assertRaises(ValueError):
                    check(lines+[hatch],pens=[.71]*(len(lines)+1))
                wrong=[.71]*len(lines)
                wrong[8]=.51
                with self.assertRaises(ValueError):
                    check(lines,pens=wrong)
                for i in range(2,len(lines)):
                    with self.subTest(mode=mode,missing=i),self.assertRaises(ValueError):
                        check(lines[:i]+lines[i+1:])
                tip,elbow=lines[-2]
                shifted=[((a[0]+1,a[1]),(b[0]+1,b[1])) for a,b in lines[-5:]]
                for bad in (lines+[lines[5]],lines+[lines[-2]],
                            lines[:-5]+shifted,lines[:-5]+lines[-2:],
                            lines[:5]+[(lines[5][0],lines[-6][1])]+lines[-5:],
                            lines[:-2]+[(tip,(elbow[0]+12,elbow[1])),lines[-1]],
                            lines[:-5]+[(tip,elbow),(elbow,(tip[0]+5,tip[1]+5))]):
                    with self.subTest(mode=mode,count=len(bad)),self.assertRaises(ValueError):
                        check(bad)
                word,box,axis=rows[-1]
                with self.assertRaises(ValueError):
                    check(lines,rows[:-1]+[(word,tuple(x+20 for x in box),axis)])
                with self.assertRaises(ValueError):
                    check(lines,rows[:-1]+[(word,box,V)])
                with self.assertRaises(ValueError):
                    check(lines[:-1]+[(elbow,(elbow[0]+PT*4,elbow[1]))])

                # Aligned, unbroken leader. Its arrow tip and both arc
                # tangencies stay unchanged. Shift only the text normal
                # to its baseline to prove a stray diagonal cannot pass.
                q=1/math.sqrt(2)
                origin=(elbow[0]-7*q*PT,elbow[1]-9*q*PT)
                middle=tuple(x+2.5*q*PT for x in origin)
                bbox=tuple(x-8 for x in middle)+tuple(x+8 for x in middle)
                data=rows[:-1]+[(word,bbox,(q,q))]+title
                def aligned(o):
                    anchors=origins(data)
                    anchors[len(rows)-1]=o
                    check_print(data,lines[:-1],'1:1',mode,'420x297',420*PT,297*PT,anchors)
                aligned(origin)
                with self.assertRaises(ValueError):
                    aligned((origin[0]-q*PT,origin[1]+q*PT))

    def test_feature_specific_errors(self):
        for site,wrong in [('outerround','6'),('innerround','R6'),('angley','26.565°'),
                           ('anglez','63.4349'),('angley','63.4349°'),('anglez','116.5651°')]:
            rows,lines,title=tokens(site)
            _,box,direction=rows[-1]
            with self.subTest(site=site,text=wrong),self.assertRaises(ValueError):
                check_print(rows[:-1]+[(wrong,box,direction)]+title,lines,'1:1',
                            'eng'+site+'drawing','420x297',420*PT,297*PT)

    def test_sheet_scale_and_clearance(self):
        for w in (210,420):
            rows,lines,title=tokens('difbevel',w)
            mode='engdifbeveldrawing'
            def check(items=rows,segments=lines,scale='1:1',metadata=title,sheet=str(w)+'x297'):
                check_print(items+metadata,segments,scale,mode,sheet,w*PT,297*PT)
            check()
            # Both values are still present, but each leg uses the wrong axis.
            swapped=[({'6':'3','3':'6'}.get(t,t),box,direction) for t,box,direction in rows]
            with self.assertRaises(ValueError):
                check(items=swapped)
            check(segments=[(b,a) for a,b in lines])
            check(items=rows+[('1 : 1',(395,135,410,148),H)])
            # A frame index or a title-block number cannot stand in for the 6 mm Y leg.
            for extra in [('6',(150,2,165,15),V),('6',((w-80)*PT,740,(w-76)*PT,755),V)]:
                check(items=rows+[extra])
                with self.assertRaises(ValueError):
                    check(items=rows[:-2]+[extra,rows[-1]])
            for i in range(2):
                with self.assertRaises(ValueError):
                    check(segments=lines+[lines[i]])
                with self.assertRaises(ValueError):
                    check(segments=[lines[i]])
                (x,y),end=lines[i]
                with self.assertRaises(ValueError):
                    check(segments=[lines[1-i],((x+i-1,y-i),end)])
            for bad in (dict(scale='2:1'),dict(scale='0:1'),dict(metadata=[]),
                        dict(sheet='420x297' if w==210 else '210x297'),
                        dict(items=rows+[('B-B',(320,400,340,415),H)]),
                        dict(items=rows+[('2:1',(395,135,410,148),H)]),
                        dict(items=rows+[('贯穿',(380,400,410,415),H)]),
                        dict(items=rows[:-1]+[('3',rows[2][1],H)])):
                with self.subTest(width=w,error=bad),self.assertRaises(ValueError):
                    check(**bad)

    def test_boss_text_split_by_stroked_sign(self):
        import pymupdf
        from check_arcslot import ink_extents, text_layer
        first=b'BT\n/helv 14 Tf\n1 0 0 1 50 60 Tm\n(33) Tj\nET'
        second=b'BT\n1 0 0 1 110 60 Tm\n(24) Tj\nET'
        gap=b'\n0 0 0 RG\n0.51 w \nq 1 0 0 1 100 60 cm\n0 0 m\n-2.1 -8 l\nS\nQ\n'
        raw=first+gap+second
        with self.assertRaises(ValueError):
            text_layer(raw)
        for bad in (gap.replace(b'Q',b''),gap.replace(b'1 0',b'2 0'),
                    gap.replace(b'S',b'W n'),gap+second,gap+b'1 0 0 1 42 0 cm\n'):
            with self.assertRaises(ValueError):
                text_layer(first+bad+second,split_diameter=True)
        with pymupdf.open() as doc:
            page=doc.new_page(width=200,height=120)
            page.insert_text((50,60),'33',fontsize=14)
            stream,=page.get_contents()
            doc.update_stream(stream,raw)
            rows=[(s,l['dir']) for b in page.get_text('dict')['blocks']
                  for l in b['lines'] for s in l['spans']]
            self.assertEqual([s['text'] for s,_ in rows],['33','24'])
            for span,axis in rows:
                quad=pymupdf.recover_quad(axis,span)
                bounds=ink_extents(page,quad,span['origin'],axis,split_diameter=True)
                self.assertGreater(bounds[1]-bounds[0],10)
            self.assertEqual(page.read_contents(),raw)

    def test_printed_ink_above_and_below_baseline(self):
        import pymupdf
        from check_arcslot import ink_extents, crosses_label
        for rotation in (0,90):
            with pymupdf.open() as doc:
                page=doc.new_page()
                page.insert_text((52,52),'66',fontsize=14,rotate=rotation)
                stream,=page.get_contents()
                raw=page.read_contents()
                doc.update_stream(stream,raw[raw.index(b'BT'):raw.index(b'ET')+2])
                line=page.get_text('dict')['blocks'][0]['lines'][0]
                span=line['spans'][0]
                axis=line['dir']
                quad=pymupdf.recover_quad(axis,span)
                left,right,below,above=ink_extents(page,quad,span['origin'],axis)
                self.assertTrue(8<above<14*span['ascender']-1)
                self.assertGreater(right-left,10)
                def at(x,y):
                    u,v=axis
                    return (52+u*x-v*y,52+v*x+u*y)
                def hit(y,pen=.5):
                    return crosses_label(at(-1,y),at(20,y),at(left,0),axis,right-left,above,below,pen)
                self.assertFalse(hit(-above-1))
                self.assertTrue(hit(-above-1,2.2))
                self.assertTrue(hit(-above+.1))
                self.assertTrue(hit(below-.1))
                self.assertFalse(hit(below+1))

    def test_installed_gate(self):
        from check_engineer import verify_product
        session=dict(status='passed',phase='done',revision='29.5.1',engineerHash='D'*64,loaded=True,
                     installModule=True,preloaded=False,probeCleanup=True,loadCode=0,unloaded=True,unloadCode=0,
                     beforeUnload=0,beforeClose=0,remaining=0,exitCode=0,monitorCorePercent=1,monitorsBefore=0,
                     exitRequested=True,closed=True,exitOk=True,errorReport=False,eventCheck='clear',
                     remainingPids=[],monitorPids=[],observationSeconds=10)
        for mode in FINISH_MODES:
            row=dict(receipt(mode),**session)
            site=mode[3:].removesuffix('part').removesuffix('drawing')
            def verify(data):
                verify_product(data,mode,'D'*64)
            verify(row)
            for key,value in {'revision':'29.5.0','probeCleanup':False,'beforeClose':1,'exitCode':1,
                              'remainingPids':[1],'monitorPids':[2],'eventCheck':'failed','unloaded':False,
                              'arcslotFilesVerified':True,'notchFilesVerified':True,'h07FilesVerified':True,
                              'r3rearFilesVerified':True,'bm02Retained':False,site+'FilesVerified':1}.items():
                with self.subTest(mode=mode,key=key),self.assertRaises(ValueError):
                    verify(dict(row,**{key:value}))
            for key in ('notchSavedMarks','r3frontDelivery','h07WorkViews','arcslotKeptX','deliveryBlocked'):
                with self.subTest(mode=mode,key=key),self.assertRaises(ValueError):
                    verify(dict(row,trial={**row['trial'],key:'verified'}))
            # New marks must not be accepted in an unrelated menu session either.
            menu=dict(session,probeHash='B'*64,mode='engmenu',commandIds='51,52,53',
                      trial=dict(stage='passed',commandIds='51,52,53',settings='opened-cancelled'))
            verify_product(menu,'engmenu','D'*64)
            for foreign in (dict(menu,**{site+'FilesVerified':True}),
                            dict(menu,trial={**menu['trial'],site+'Geometry':'verified'})):
                with self.subTest(site=site),self.assertRaises(ValueError):
                    verify_product(foreign,'engmenu','D'*64)

    def test_installed_pair_and_source_digests(self):
        from check_installed_h07 import BY_MODE, STEM, check_files
        from pathlib import Path
        from tempfile import TemporaryDirectory
        for mode in FINISH_MODES:
            trial=receipt(mode)['trial']
            site=mode[3:].removesuffix('part').removesuffix('drawing')
            paths={'demo.SLDPRT':'partHash',STEM+'.SLDDRW':site+'DrawingSha256',STEM+'.pdf':site+'PdfSha256'}
            if mode.endswith('drawing'):
                paths['demo.SLDDRW']=site+'InputSha256'
            self.assertEqual(BY_MODE[mode],paths)
            # Hash-only test markers. These files contain no geometry or PDF.
            with TemporaryDirectory() as tmp:
                folder=Path(tmp)
                (folder/'demo-复核').mkdir()
                for name,key in paths.items():
                    (folder/name).write_bytes(key.encode())
                check_files(folder,trial,mode)
                for name,key in paths.items():
                    (folder/name).write_bytes(b'changed')
                    with self.subTest(mode=mode,name=name),self.assertRaises(ValueError):
                        check_files(folder,trial,mode)
                    (folder/name).write_bytes(key.encode())
                (folder/(STEM+'.extra')).write_bytes(b'extra')
                with self.assertRaises(ValueError):
                    check_files(folder,trial,mode)
