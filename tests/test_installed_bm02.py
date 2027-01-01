"""Offline BM-02 evidence and printed-vector tests. No desktop or network."""
from hashlib import sha256
from math import cos, sin, tau
import json
import os
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch

from check_engineer import verify_product
import check_installed_bm02 as bm
import compare_bm02_hand as paired
from test_h13_callouts import depth, dia, shoulder, word
import test_installed_h07 as h07


def sheet(scale=.5,tapped=False,lh=False,fine=False):
    left,bottom=48,126
    right,top=left+250*scale,bottom-150*scale
    corners=[(left,top),(right,top),(right,bottom),(left,bottom)]
    lines=list(zip(corners,corners[1:]+corners[:1]))
    words=[]
    radii=(4.4,5.25) if fine else (4.25 if lh else 2.5,3.4)
    for x,r,lift,text in ((35,radii[0],12,'5'),(90,radii[1],36,'6.8')):
        cx,cy=left+x*scale,bottom-30*scale
        x,y=left-18,cy-lift
        ratio=r*scale/bm.dist((x,y),(cx,cy))
        px,py=cx+(x-cx)*ratio,cy+(y-cy)*ratio
        lines.append(((px,py),(x,y)))
        if tapped:
            if fine:
                lines.append(((x-19,y),(x,y)))
                words.append(word(x-17,y-2.5,'M10×1.25' if text=='5' else 'M12x1.5'))
                continue
            if lh and text=='5':
                lines.append(((x-18,y),(x,y)))
                words.extend([word(x-16,y-2.5,'M10'),word(x-9,y-2.5,'-LH')])
                continue
            lines.append(((x-5,y),(x,y)))
            words.append(word(x-4,y-2.5,'M6' if text=='5' else 'M8'))
            continue
        lines.append(((x-22,y),(x,y)))
        lines+=dia(x-19,y-2.5)
        words.extend([word(x-15,y-2.5,text),word(x-8,y-2.5,'贯穿')])
    for x in (0,35,90):
        px=left+x*scale
        lines.append(((px,bottom-(20*scale if x else 0)),(px,bottom+30)))
    return lines,words


def thin_side(scale):
    x,y=48+290*scale,126-150*scale
    corners=[(x,y),(x+10*scale,y),(x+10*scale,126),(x,126)]
    return list(zip(corners,corners[1:]+corners[:1])),word(x+5*scale-1,y-16,'10')


def compound_sheet(cross=False):
    # Synthetic vector unit fixture only. Model scale 1:2, native 4 mm text.
    lines=[]
    for l,r in ((100,225),(350,357.5)):
        corners=[(l,65),(r,65),(r,140),(l,140)]
        lines.extend(zip(corners,corners[1:]+corners[:1]))
    words=[word(161,40,'250'),word(353,40,'15')]
    words.extend(word(100+x/2-1,175,str(x)) for x in (0,35,90))
    words.extend(word(255,140-y/2,str(y)) for y in (0,30,150))
    for x,d,y in ((35,7,116),(90,10,146 if cross else 104)):
        cx,cy=100+x/2,125
        for diameter in (5,6,d):
            r=diameter/4
            path=[(cx+r*cos(i*tau/48),cy+r*sin(i*tau/48)) for i in range(48)]
            path=path[:41] if diameter==6 else path+[path[0]]
            lines.extend(zip(path,path[1:]))
        ratio=d/4/bm.dist((60,y),(cx,cy))
        lines.append(((cx+(60-cx)*ratio,cy+(y-cy)*ratio),(60,y)))
        lines.append(((36,y),(60,y)))
        words.append(word(38,y-2.5,'M6'))
        if x==35:
            words.append(word(38,y+2.5,'1×45°'))
        else:
            lines+=shoulder(37,y+2.5)+dia(46,y+2.5)+depth(53,y+2.5)
            words.extend([word(48,y+2.5,'10'),word(56,y+2.5,'5')])
    for x in (100,117.5,145):
        lines.append(((x,140 if x==100 else 128),(x,175)))
    return lines,words


class BM02PDF(unittest.TestCase):
    def test_linked_notes_without_shelves_report_both_sites_in_one_pass(self):
        lines,words=compound_sheet()
        for mode in bm.COMPOUND:
            for missing in [(35,), (90,), (35,90)]:
                omitted={((36,y),(60,y)) for x,y in [(35,116),(90,104)] if x in missing}
                with self.assertRaises(ValueError) as failure:
                    bm.check_callouts([line for line in lines if line not in omitted],words,mode)
                self.assertEqual(str(failure.exception).splitlines(),
                    [f'Unverified drawing trial: TC-TAP-04 X{x} missing or repeated shelf' for x in missing])

    def test_r139_replacing_padding_must_preserve_both_rows_and_radial_leaders(self):
        # On the R139 copy the narrowed underline ended 4.689 mm before
        # the end of 45°. Widening it moved the bend but not the rim pick.
        lines,words=compound_sheet()
        for mode in bm.COMPOUND:
            bm.check_callouts(lines,words,mode)
            overrun=[(t,(60.2,y,64.689,b)) if t=='1×45°' else (t,(x,y,r,b))
                     for t,(x,y,r,b) in words]
            with self.assertRaisesRegex(ValueError,'X35 displaced'):
                bm.check_callouts(lines,overrun,mode)
            for x,y in ((35,116),(90,104)):
                # Keep the same attached tip on the correct circle, but
                # move the joined shelf far enough to miss the hole axis.
                bent=[(a,(93,y)) if b==(60,y) else (a,b) for a,b in lines]
                with self.assertRaisesRegex(ValueError,'leader at X='+str(x)):
                    bm.check_callouts(bent,words,mode)

    def test_r130_underlined_note_below_both_rows_is_not_a_separator(self):
        # Reproduce the measured row heights relative to a connected shelf.
        lines,words=compound_sheet()
        for mode in bm.COMPOUND:
            for failed in [(35,), (90,), (35,90)]:
                shifted=[]
                for text,box in words:
                    a,t,b,d=box
                    site=35 if (t+d)/2>110 else 90
                    delta=0
                    if site in failed and a<60:
                        delta=(6.73 if site==35 else 6.71)-2.5 if text=='M6' else 4.7
                    shifted.append((text,(a,t-delta,b,d-delta)))
                moved=[((x,y-4.7),(u,v-4.7)) if 90 in failed and max(x,u)<60 and
                       abs(y-106.5)<2.5 and abs(v-106.5)<2.5 else ((x,y),(u,v))
                       for (x,y),(u,v) in lines]
                with self.assertRaises(ValueError) as failure:
                    bm.check_callouts(moved,shifted,mode)
                errors=str(failure.exception).splitlines()
                self.assertEqual(len(errors),len(failed))
                for x,error in zip(failed,errors):
                    self.assertIn(f'TC-TAP-04 X{x} ',error)

    def test_compound_requires_both_pilots_rims_and_thread_arcs(self):
        lines,words=compound_sheet()
        for mode in bm.COMPOUND:
            bm.check_callouts(lines,words,mode)
            bm.check_callouts([(b,a) for a,b in lines],list(reversed(words)),mode)
            # Break a middle segment of each ring/partial arc. Shortening
            # a free thread end alone still leaves a legitimate open arc.
            arcs=[next(i for i,(a,b) in enumerate(lines) if a==(cx,125+d/4))
                  for cx,diameters in ((117.5,(5,6,7)),(145,(5,6,10))) for d in diameters]
            for index in (4,*arcs,*range(len(lines)-3,len(lines))):
                with self.subTest(mode=mode,index=index),self.assertRaises(ValueError):
                    bm.check_callouts(lines[:index]+lines[index+1:],words,mode)
                with self.assertRaises(ValueError):
                    bm.check_callouts(lines+[lines[index]],words,mode)
            with self.assertRaisesRegex(ValueError,'leader crosses X witness'):
                bm.check_callouts(*compound_sheet(cross=True),mode)
            with self.assertRaises(ValueError):
                bm.check_callouts(*sheet(tapped=True),mode)
            pilot=(117.5,125)
            factor=1.25/bm.dist(pilot,(60,116))
            leader=((117.5-57.5*factor,125-9*factor),(60,116))
            with self.assertRaisesRegex(ValueError,'extra leader'):
                bm.check_callouts(lines+[leader],words,mode)
            tip=next(i for i,(a,b) in enumerate(lines) if b==(60,116))
            with self.assertRaisesRegex(ValueError,'missing or repeated leader'):
                bm.check_callouts(lines[:tip]+[leader]+lines[tip+1:],words,mode)

    def test_compound_native_counterbore_uses_one_complete_symbol_size(self):
        lines,words=compound_sheet()
        y=106.5
        start=lines.index(shoulder(37,y)[0])
        plain=lines[:start]+lines[-3:]
        def scaled(group,x,s=3.5/4,offset=0):
            return [tuple((x+(u-x)*s,y+(v-y)*s+offset) for u,v in line) for line in group]
        u,d,z=shoulder(37,y),dia(46,y),depth(53,y)
        small=scaled(u,37)+scaled(d,46)+scaled(z,53)
        for mode in bm.COMPOUND:
            bm.check_callouts(plain+small,words,mode)
            bm.check_callouts(plain+[(b,a) for a,b in reversed(small)],words,mode)
            for i,line in enumerate(small):
                for bad in (small[:i]+small[i+1:],small+[line]):
                    with self.subTest(mode=mode,index=i,count=len(bad)),self.assertRaises(ValueError):
                        bm.check_callouts(plain+bad,words,mode)
            for bad in (u+small[3:],small[:-4]+z,scaled(u+d+z,37,.92),
                        scaled(u,37,offset=.5)+small[3:],small[:3]+scaled(d,46,offset=-.35)+small[-4:],
                        small[:-4]+scaled(z,53,offset=.5),small+[((48,105),(48.1,105.1))],
                        small[:3]+scaled(depth(46,y),46)+scaled(dia(53,y),53),
                        scaled([((37,y-1.58),(40.16,y+1.58)),((40.16,y+1.58),(43.32,y-1.58))],37)+small[3:]):
                with self.assertRaises(ValueError):
                    bm.check_callouts(plain+bad,words,mode)

    def test_compound_requires_chamfer_and_vector_counterbore_on_own_shelves(self):
        lines,words=compound_sheet()
        for mode in bm.COMPOUND:
            for i,t in ((-5,'M8'),(-4,'1×90°'),(-4,'C1'),(-4,'1×45'),(-3,'M6-6H'),
                        (-2,'UD10'),(-2,'7'),(-1,'Z5'),(-1,'10'),(1,'14')):
                changed=words.copy()
                changed[i]=t,words[i][1]
                with self.subTest(i=i,t=t),self.assertRaises(ValueError):
                    bm.check_callouts(lines,changed,mode)
            for extra in ('M6','反面','底孔','A-A','沉头','5','1×45°','10'):
                with self.subTest(extra=extra),self.assertRaises(ValueError):
                    bm.check_callouts(lines,words+[word(50,111.5,extra)],mode)
            for detached in ('1×45°','⌵Ø10','⌴Ø10↧5'):
                with self.assertRaises(ValueError):
                    bm.check_callouts(lines,words+[word(400,210,detached)],mode)
            overlap=words.copy()
            overlap[-2]=word(50.5,106.5,'10')
            with self.assertRaisesRegex(ValueError,'overlapping'):
                bm.check_callouts(lines,overlap,mode)
            sink=[((37,104.92),(40.16,108.08)),((40.16,108.08),(43.32,104.92))]
            u=lines.index(shoulder(37,106.5)[0])
            slash=lines.index(dia(46,106.5)[0])
            for bad in (lines[:u]+sink+lines[u+3:],lines+sink,lines+dia(48,118.5),
                        lines+[((50,97),(50,110))],lines[:slash]+lines[slash+1:],lines[:-7]+lines[-3:]):
                with self.assertRaises(ValueError):
                    bm.check_callouts(bad,words,mode)

    def test_thin_wizard_depth_is_not_a_printed_dimension(self):
        for scale in (.25,.5,1):
            lines,words=sheet(scale,tapped=True)
            x,y=48+290*scale,126-150*scale
            edges,label=thin_side(scale)
            words.extend([label,word(x-15,y,'150')])
            for mode in bm.THIN:
                bm.check_callouts(lines+edges,words,mode)
                for i in range(4):
                    with self.assertRaisesRegex(ValueError,'side'):
                        bm.check_callouts(lines+edges[:i]+edges[i+1:],words,mode)
                for extra in ('15','19','深15','M8','THROUGH','底孔','19.00'):
                    with self.assertRaises(ValueError):
                        bm.check_callouts(lines+edges,words+[word(99,99,extra)],mode)
                for wrong in (word(x,y-16,'15'),word(x+16,y-16,'10')):
                    with self.assertRaisesRegex(ValueError,'dimension'):
                        bm.check_callouts(lines+edges,words[:2]+[wrong],mode)

    def test_fine_pitch_must_print_once_on_the_correct_shelf(self):
        for mode in bm.FINE:
            for scale in (.25,.4,.5,1):
                lines,words=sheet(scale,tapped=True,fine=True)
                bm.check_callouts(lines,words,mode)
                split=[]
                for text,(x,y,_,_) in words:
                    split.extend(word(x+i*2,y+1.5,t) for i,t in enumerate(text.replace('x','X')))
                bm.check_callouts(lines,list(reversed(split)),mode)
                wrong=sheet(scale,tapped=True,lh=True)[0]
                with self.assertRaisesRegex(ValueError,'wrong fine tap rim'):
                    bm.check_callouts(lines[:4]+[wrong[4]]+lines[5:],words,mode)
                with self.assertRaises(ValueError):
                    bm.check_callouts(lines[:6]+[wrong[6]]+lines[7:],words,mode)
            for index,wrong in enumerate((('M10','M10×1.5','M10X1,25','M10X1a25','M10*1.25','M10×1.25×1.25',
                                           'M10X1.25-6H','M10X1.25-LH','M10X1.25贯穿','M12X1.5'),
                                          ('M12','M12x1.75','M12X1.50','M12X1.5-RH','M12X1.5深15','M10X1.25'))):
                for label in wrong:
                    changed=words.copy()
                    changed[index]=(label,words[index][1])
                    with self.subTest(mode=mode,label=label),self.assertRaises(ValueError):
                        bm.check_callouts(lines,changed,mode)
            bm.check_callouts(lines,words+[word(70,100,'150'),word(80,120,'0.561')],mode)
            for extra in ('×1.25','x1.5','X','M10X1.25','1.5','1.25','8.8','10.5',
                          '6H','-LH','-RH','左旋','THRU','底孔'):
                with self.subTest(mode=mode,extra=extra),self.assertRaises(ValueError):
                    bm.check_callouts(lines,words+[word(70,100,extra)],mode)
            for invalid in (split[1:],split[:-1],split+[split[-1]],split[:-1]+[word(70,100,'5')],
                            split[:-1]+[word(25,lines[7][1][1]+2,'5')]):
                with self.assertRaises(ValueError):
                    bm.check_callouts(lines,invalid,mode)
            with self.assertRaises(ValueError):
                bm.check_callouts(lines,words,bm.LH[0])

    def test_lh_measured_rim_and_visible_qualifier(self):
        for mode in bm.LH:
            lines,words=sheet(tapped=True,lh=True)
            bm.check_callouts(lines,words,mode)
            for suffix in ('','-RH','-LH-LH','×1.5','-lh'):
                with self.assertRaises(ValueError):
                    bm.check_callouts(lines,[words[0],(suffix,words[1][1]),words[2]],mode)
            with self.assertRaises(ValueError):
                bm.check_callouts(sheet(tapped=True)[0],words,mode)
            with self.assertRaises(ValueError):
                bm.check_callouts(lines,words,bm.TAP_MODE)

    def test_through_pairs_require_each_witness(self):
        for mode in (m for m in bm.MODES if m not in bm.DEPTH+bm.COMPOUND):
            lines,words=sheet(tapped=mode in bm.TAPPED,lh=mode in bm.LH,fine=mode in bm.FINE)
            if mode in bm.THIN:
                edges,label=thin_side(.5)
                lines=edges+lines
                words.append(label)
            bm.check_callouts(lines,words,mode)
            for i in (-3,-2,-1):
                with self.subTest(mode=mode,missing=i),self.assertRaisesRegex(ValueError,'ambiguous X witness'):
                    bm.check_callouts(lines[:i]+lines[len(lines)+i+1:],words,mode)
                with self.subTest(mode=mode,extra=i),self.assertRaisesRegex(ValueError,'ambiguous X witness'):
                    bm.check_callouts(lines+[lines[i]],words,mode)

    def test_leader_must_not_cross_neighbour_ordinate(self):
        # Reflect the X90 leader below its centre and move the entire
        # shelf with it. Its label and attachment are still correct.
        for mode in (m for m in bm.MODES if m not in bm.DEPTH+bm.COMPOUND):
            tapped=mode in bm.TAPPED
            lines,words=sheet(tapped=tapped,lh=mode in bm.LH,fine=mode in bm.FINE)
            i=6 if tapped else 6+len(dia(0,0))
            (px,py),(x,y)=lines[i]
            cy=126-30*.5
            dy=2*(cy-y)
            lines[i]=((px,2*cy-py),(x,y+dy))
            for j in range(i+1,len(lines)-3):
                (a,b),(c,d)=lines[j]
                lines[j]=((a,b+dy),(c,d+dy))
            for j in range(len(words)-(1 if tapped else 2),len(words)):
                text,(a,b,c,d)=words[j]
                words[j]=text,(a,b+dy,c,d+dy)
            with self.subTest(mode=mode),self.assertRaisesRegex(ValueError,'leader crosses X witness'):
                bm.check_callouts(lines,words,mode)

    def test_taps_must_use_own_short_shelves(self):
        for scale in (.25,.4,.5,1):
            lines,words=sheet(scale,True)
            bm.check_callouts(lines,words,bm.TAP_MODE)
            bm.check_callouts([(b,a) for a,b in lines],list(reversed(words)),bm.TAP_MODE)
            with self.assertRaises(ValueError):
                bm.check_callouts(lines,words)
            with self.assertRaises(ValueError):
                bm.check_callouts(*sheet(scale),bm.TAP_MODE)
        for i in range(4,8):
            with self.subTest(line=i),self.assertRaises(ValueError):
                bm.check_callouts(lines[:i]+lines[i+1:],words,bm.TAP_MODE)
            with self.subTest(dup=i),self.assertRaises(ValueError):
                bm.check_callouts(lines+[lines[i]],words,bm.TAP_MODE)

    def test_drawing_callouts_keep_plain_and_threaded_rules_separate(self):
        for mode in (bm.DRAWING,bm.TAP_DRAWING):
            tapped=mode==bm.TAP_DRAWING
            bm.check_callouts(*sheet(tapped=tapped),mode)
            with self.assertRaises(ValueError):
                bm.check_callouts(*sheet(tapped=not tapped),mode)

    def test_tap_labels_swapped_missing_extra_or_obscured(self):
        lines,words=sheet(tapped=True)
        x,y=lines[5][1]
        first,second=words
        def reject(items,strokes=None):
            with self.assertRaises(ValueError):
                bm.check_callouts(lines+(strokes or []),items,bm.TAP_MODE)
        reject([('M8',first[1]),('M6',second[1])])
        reject([first])
        reject([first,second,first])
        for text in ('M','M6-6H','M6×1','M6贯穿','M60','6','M8','M6底孔','M6 深15'):
            with self.subTest(text=text):
                reject([(text,first[1]),second])
        for text in ('1','底孔','贯穿','5','M6'):
            reject(words+[word(x-4,y+2.5,text)])
        reject(words,dia(x-3,y-2.5))
        reject(words,[((x-3,y-10),(x-3,y+10))])
        reject(words+[word(x-1,y-3,'8')])
        reject([word(x-4,y-4,'M6'),second])
        reject([word(x-4,y-2.5,'M'),word(x-3,y-2.5,'6'),second])
        bm.check_callouts(lines,[word(x-4,y-2.5,'M'),word(x-2,y-2.5,'6'),second,
                                  word(120,115,'150')],bm.TAP_MODE)

    def test_scaled_front_and_original_glyph_roles(self):
        for scale in (.25,.4,.5,1):
            lines,words=sheet(scale)
            bm.check_callouts(lines,words)
            bm.check_callouts([(b,a) for a,b in lines],list(reversed(words)))

    def test_neighbouring_diameters_need_independent_rows(self):
        # Original failed export. Two shelves were only 4.83 mm apart.
        lines=[((57.30,80.40),(79.31,80.40))]+dia(59.4,77.9)
        words=[word(62,77.9,'6.80'),word(71,77.9,'贯穿')]
        bm._plain_row(lines,words,(79.31,80.40),6.8)
        with self.assertRaisesRegex(ValueError,'displaced or second row'):
            bm._plain_row(lines,words+[word(64.66,82.91,'5')],(79.31,80.40),6.8)

    def test_no_invented_threads_sections_or_fits(self):
        lines,words=sheet()
        for note in ('M6','M8×1.25','m 12','螺纹','配合','A-A','剖视','贯穿'):
            with self.subTest(note=note),self.assertRaises(ValueError):
                bm.check_callouts(lines,words+[word(60,70,note)])
        for i,note in ((0,'6.8'),(2,'5'),(2,'6.8H7'),(1,'深'),(1,'2×贯穿')):
            copy=words.copy()
            copy[i]=(note,copy[i][1])
            with self.assertRaises(ValueError):
                bm.check_callouts(lines,copy)
        with self.assertRaises(ValueError):
            bm.check_callouts(lines,[('6.8',words[0][1]),words[1],('5',words[2][1]),words[3]])

    def test_missing_or_ambiguous_geometry(self):
        lines,words=sheet()
        for i in (0,1,4,5,6,7,len(lines)-1):
            with self.subTest(i=i),self.assertRaises(ValueError):
                bm.check_callouts(lines[:i]+lines[i+1:],words)
        for item in (lines[4],lines[5],lines[6]):
            with self.assertRaises(ValueError):
                bm.check_callouts(lines+[item],words)
        with self.assertRaises(ValueError):
            bm.check_callouts(lines[:4]+[((65.5,111),lines[4][1])]+lines[5:],words)


class BM02Receipt(unittest.TestCase):
    def setUp(self):
        self.configure(bm.MODE)

    def configure(self,mode):
        base=h07.InstalledH07()
        base.setUp()
        self.files=base.files
        self.trial={k:v for k,v in base.trial.items() if not k.startswith('h07')}
        self.trial.update(bm02Bound='plain-through-2',bm02Source='unchanged',bm02Reopened='3',
                          bm02ReviewButton='available',bm02DatumPrompt='verified',bm02SavePrompt='verified',
                          bm02Formats='default',bm02Delivery='SLDDRW+PDF',bm02SheetMm='210x297',
                          bm02Rim='35,30,5/90,30,6.8',bm02DrawingSha256=sha256(b'drawing').hexdigest(),
                          bm02PdfSha256=sha256(b'pdf').hexdigest())
        for prefix in ('bm02Work','bm02Saved'):
            self.trial.update({prefix+k:v for k,v in dict(X='0,35,90',Y='0,30,150',Widths='250',
                Thickness='15',XOverrides='0',YOverrides='0',XRefs='E/E/E+S',YRefs='E/E+E/E',
                Views='3',Sections='0',Face='both',Marks='D5:THRU,D6.8:THRU',References='verified',
                Printed0='<MOD-DIAM>5贯穿',Printed1='<MOD-DIAM>6.80贯穿',Remaining='0/0',Segments='1/1',Threads='0').items()})
        self.row=base.row
        del self.row['h07FilesVerified']
        self.row.update(mode='engbm02part',bm02FilesVerified=True,trial=self.trial)
        if mode in bm.TAPPED:
            self.tapped()
        if mode in bm.COMPOUND:
            self.row['mode']=mode
            self.trial.update(bm02Bound='tap-compound-2',bm02TapDesign='M6x1-6H:14/M6x1-6H:10',
                              bm02Rim='35,30,7/90,30,10',bm02SheetMm='420x297')
            if mode in bm.DRAWINGS:
                self.trial['bm02OpenLock']='present'
            for prefix in ('bm02Work','bm02Saved'):
                self.trial.update({prefix+k:v for k,v in dict(Face='front/front',Segments='2/2',
                    XRefs='E/E+E/E+E',YRefs='E/E+E/E+E',
                    Printed0='M6:C1X45',Printed1='M6:CB10Z5',Marks='M6:C1X45,M6:CB10Z5').items()})
        if mode in bm.THIN:
            self.row['mode']=mode
            self.trial.update(bm02ThinThreadMm='10.000000000000002',bm02ThinInput='M8:blind:15/15',bm02ThinWizard='M8:blind:10/15',bm02TapDesign='M6x1-6H:10/M8x1.25-6H:10',
                              bm02WorkThickness='10',bm02SavedThickness='10')
        if mode in bm.DEPTH:
            self.row['mode']=mode
            self.trial.update(bm02Bound='tap-depth-2',bm02TapDesign='M8x1.25-6H:25/M8x1.25-6H:16',
                              bm02Rim='35,30,6.8/90,30,6.8',bm02Reopened='4',bm02SheetMm='420x297')
            for prefix in ('bm02Work','bm02Saved'):
                self.trial.update({prefix+k:v for k,v in dict(Views='4',Sections='1',Face='both/front',
                    Remaining='0/2.957074',Segments='1/2',Thickness='25',Printed0='M8',
                    Printed1='M8:Z16/D6.8:Z20/TIP118',Marks='M8,M8:Z16/D6.8:Z20/TIP118').items()})
        if mode in bm.FINE:
            self.row['mode']=mode
            self.trial.update(bm02Bound='tap-fine-through-2',bm02TapDesign='M10x1.25-6H:15/M12x1.5-6H:15',
                              bm02Rim='35,30,8.8/90,30,10.5')
            for prefix in ('bm02Work','bm02Saved'):
                self.trial.update({prefix+'Printed0':'M10X1.25',prefix+'Printed1':'M12X1.5',
                                   prefix+'Marks':'M10X1.25,M12X1.5'})
        if mode in bm.LH:
            self.row['mode']=mode
            self.trial.update(bm02Bound='tap-lh-through-2',bm02TapDesign='M10x1.5-6H-LH:15/M8x1.25-6H-RH:15',
                              bm02Rim='35,30,8.5/90,30,6.8')
            for prefix in ('bm02Work','bm02Saved'):
                self.trial.update({prefix+'Printed0':'M10-LH',prefix+'Marks':'M10-LH,M8'})
        if mode in bm.SUPPRESSED:
            self.row['mode']=mode
            self.trial['bm02Suppressed']='170/90/12'
        if mode in bm.DRAWINGS:
            self.row['mode']=mode
            self.files['demo.SLDDRW']=b'original'
            self.trial.update(entryPoint='SLDDRW',bm02Initial='4/0/0',bm02KeptX='0,35,90',
                              bm02Input='unchanged',bm02Repeat='unchanged',
                              bm02InputSha256=sha256(b'original').hexdigest())

    def tapped(self):
        self.row['mode']=bm.TAP_MODE
        self.trial.update(bm02Bound='tap-through-2',bm02TapDesign='M6x1-6H:15/M8x1.25-6H:15')
        for prefix in ('bm02Work','bm02Saved'):
            self.trial.update({prefix+k:v for k,v in dict(Threads='2',Marks='M6,M8',
                                                         Printed0='M6',Printed1='M8').items()})

    def test_compound_must_keep_geometry_design_and_printed_marks_on_reopen(self):
        for mode in bm.COMPOUND:
            self.configure(mode)
            def check(trial):
                verify_product(dict(self.row,trial=trial),mode,self.row['engineerHash'])
            check(self.trial)
            for key in self.trial:
                with self.subTest(mode=mode,missing=key),self.assertRaises(ValueError):
                    check({k:v for k,v in self.trial.items() if k!=key})
            invalid=dict(bm02Bound='tap-through-2',bm02Rim='35,30,5/90,30,5',bm02Reopened='4',
                         bm02TapDesign='M6x1-6H:15/M6x1-6H:15',bm02ThinWizard='M8:blind:10/15')
            for prefix in ('bm02Work','bm02Saved'):
                invalid.update({prefix+k:v for k,v in dict(Face='both/front',Segments='1/2',Views='4',
                    Sections='1',Remaining='0/5',Printed0='M6',Printed1='M6:CS10X90',Printed2='M6',
                    Thickness='10',Threads='1',Marks='M6:CB10Z5,M6:C1X45',References='').items()})
            for key,bad in invalid.items():
                with self.subTest(mode=mode,field=key),self.assertRaises(ValueError):
                    check({**self.trial,key:bad})
            for marks in ('M6,M6','M6:C1X90,M6:CB10Z5','M6:C1X45,M6:CS10X90'):
                bad=self.trial.copy()
                for prefix in ('bm02Work','bm02Saved'):
                    bad.update({prefix+'Marks':marks,prefix+'Printed0':marks.split(',')[0],
                                prefix+'Printed1':marks.split(',')[1]})
                with self.assertRaises(ValueError):
                    check(bad)

    def test_compound_delivery_rejects_failure_evidence_and_wrong_upgrade_facts(self):
        for mode in bm.COMPOUND:
            self.configure(mode)
            def check(trial,**session):
                verify_product(dict(self.row,trial=trial,**session),mode,self.row['engineerHash'])
            if mode in bm.DRAWINGS:
                check(dict(self.trial,bm02OpenLock='absent'))
                with self.assertRaises(ValueError):
                    check({k:v for k,v in self.trial.items() if k!='bm02OpenLock'},bm02OpenLock='present')
            for key in ('bm02SaveIssue','bm02Retained','bm02FailureClosed','bm02FailureWorkSha256',
                        'bm02CleanupError','bm02RejectedSite','bm02Rejection','bm02ExtraField'):
                with self.subTest(mode=mode,trial=key),self.assertRaises(ValueError):
                    check({**self.trial,key:None})
                with self.subTest(mode=mode,session=key),self.assertRaises(ValueError):
                    check(self.trial,**{key:None})
            invalid=dict(bm02SheetMm='210x297',bm02OpenLock='invalid' if mode in bm.DRAWINGS else 'present')
            for prefix in ('bm02Work','bm02Saved'):
                invalid.update({prefix+axis:'E/E+S/E+E' for axis in ('XRefs','YRefs')})
            for key,bad in invalid.items():
                with self.subTest(mode=mode,key=key),self.assertRaises(ValueError):
                    check({**self.trial,key:bad})

    def test_thin_must_read_overshooting_wizard_and_physical_through_tap(self):
        for mode in bm.THIN:
            self.configure(mode)
            bm.verify_delivery(self.row,mode)
            for field,wrong in dict(bm02ThinThreadMm='9.99999999',bm02ThinInput='M8:blind:10/15',bm02ThinWizard='M8:through:10/15',bm02SavedPrinted1='M8深15',
                    bm02TapDesign='M6x1-6H:10/M8x1.25-6H:15',bm02WorkThickness='15',
                    bm02SavedThickness='15',bm02WorkRemaining='0/1',bm02SavedFace='both/front').items():
                with self.subTest(field=field),self.assertRaises(ValueError):
                    bm.verify_delivery(dict(self.row,trial={**self.trial,field:wrong}),mode)
            del self.trial['bm02ThinWizard']
            with self.assertRaises(ValueError):
                bm.verify_delivery(self.row,mode)

    def test_tap_uses_verified_design_on_both_reads(self):
        digest=self.row['engineerHash']
        with self.assertRaises(ValueError):
            verify_product(dict(self.row,mode=bm.TAP_MODE),bm.TAP_MODE,digest)
        with self.assertRaises(ValueError):
            verify_product(dict(self.row,trial=dict(self.trial,bm02TapDesign='')),bm.MODE,digest)
        self.tapped()
        verify_product(self.row,bm.TAP_MODE,digest)
        with self.assertRaises(ValueError):
            verify_product(dict(self.row,mode=bm.MODE),bm.MODE,digest)
        for name in self.trial:
            with self.subTest(missing=name),self.assertRaises(ValueError):
                verify_product(dict(self.row,trial={k:v for k,v in self.trial.items() if k!=name}),bm.TAP_MODE,digest)
        for change in ('','M6x1-6H:15/M8x1-6H:15','M8x1.25-6H:15/M6x1-6H:15','M6x1-6H:12/M8x1.25-6H:15'):
            with self.subTest(design=change),self.assertRaises(ValueError):
                verify_product(dict(self.row,trial=dict(self.trial,bm02TapDesign=change)),bm.TAP_MODE,digest)
        for prefix in ('bm02Work','bm02Saved'):
            for key,value in dict(Threads='0',Marks='M8,M6',Printed0='M6贯穿',Printed1='M8×1.25').items():
                with self.subTest(key=prefix+key),self.assertRaises(ValueError):
                    verify_product(dict(self.row,trial={**self.trial,prefix+key:value}),bm.TAP_MODE,digest)

    def test_hand_must_survive_reopen(self):
        for mode in bm.LH:
            self.configure(mode)
            verify_product(self.row,mode,self.row['engineerHash'])
            for key,value in dict(bm02WorkPrinted0='M10',bm02SavedPrinted0='M10-RH',bm02SavedPrinted1='M8-LH',
                    bm02TapDesign='M10x1.5-6H-RH:15/M8x1.25-6H-RH:15',bm02Rim='35,30,5/90,30,6.8').items():
                with self.assertRaises(ValueError):
                    verify_product(dict(self.row,trial={**self.trial,key:value}),mode,self.row['engineerHash'])

    def test_fine_design_and_printed_pitch_must_survive_reopen(self):
        for mode in bm.FINE:
            self.configure(mode)
            digest=self.row['engineerHash']
            verify_product(self.row,mode,digest)
            for key in self.trial:
                with self.subTest(mode=mode,missing=key),self.assertRaises(ValueError):
                    verify_product(dict(self.row,trial={k:v for k,v in self.trial.items() if k!=key}),mode,digest)
            for key,value in dict(bm02Bound='tap-through-2',bm02TapDesign='M10x1.5-6H:15/M12x1.25-6H:15',
                                  bm02Rim='35,30,8.5/90,30,10.5').items():
                with self.subTest(mode=mode,key=key),self.assertRaises(ValueError):
                    verify_product(dict(self.row,trial={**self.trial,key:value}),mode,digest)
            for prefix in ('bm02Work','bm02Saved'):
                for key,value in dict(Printed0='M10',Printed1='M12X1.5-LH',Printed2='M12X1.5',
                                      Marks='M10X1.25,M12X1.75',Threads='1').items():
                    with self.subTest(mode=mode,key=prefix+key),self.assertRaises(ValueError):
                        verify_product(dict(self.row,trial={**self.trial,prefix+key:value}),mode,digest)
            # Even identical work and reopened labels must match literally.
            for label in ('M10X1a25','M10X1,25','M10x1.25','M10×1.25','M10X1.25-6H'):
                bad=dict(self.trial,bm02WorkPrinted0=label,bm02SavedPrinted0=label)
                with self.subTest(mode=mode,label=label),self.assertRaises(ValueError):
                    verify_product(dict(self.row,trial=bad),mode,digest)

    def test_fine_pair_must_reaudit_the_same_specimen_on_both_entries(self):
        self.configure(bm.FINE[0])
        part=bm._features(self.row)
        self.configure(bm.FINE[1])
        drawing=bm._features(self.row)
        drawing.update(runId='9'*32,fixtureId='8'*32)
        stage=Path('stage')
        with patch.object(paired,'checked',side_effect=[part,drawing]), \
             patch.object(paired,'page',side_effect=['gray','gray']):
            self.assertEqual(paired.check(stage,*map(Path,bm.FINE)),'gray')
        for names in (bm.FINE[::-1],(bm.FINE[0],bm.LH[1]),(bm.LH[0],bm.FINE[1])):
            with self.assertRaisesRegex(ValueError,'same specimen'):
                paired.check(stage,*map(Path,names))
        with self.assertRaisesRegex(ValueError,'printed page'):
            paired.compare(part,drawing,'gray','changed',bm.FINE)
        with self.assertRaisesRegex(ValueError,'thread specification'):
            paired.compare(part,drawing,'gray','gray',bm.LH)
        for key,value in dict(runId=part['fixtureId'],probeHash='F'*64,files=part['files'],
                              features=drawing['features'][::-1]).items():
            with self.subTest(key=key),self.assertRaises(ValueError):
                paired.compare(part,{**drawing,key:value},'gray','gray',bm.FINE)
        for row in (part,drawing):
            row['features'][0]['thread']['pitch']=1.5
        with self.assertRaisesRegex(ValueError,'thread specification'):
            paired.compare(part,drawing,'gray','gray',bm.FINE)

    def test_installed_evidence(self):
        digest=self.row['engineerHash']
        verify_product(self.row,bm.MODE,digest)
        for key,value in dict(mode='engh07part',h07FilesVerified=True,bm02FilesVerified=1,
                              runId=self.trial['fixtureId'],moduleBeforeLoad=True,templateHash='').items():
            with self.subTest(key=key),self.assertRaises(ValueError):
                verify_product({**self.row,key:value},bm.MODE,digest)
        for key in self.trial:
            with self.subTest(missing=key),self.assertRaises(ValueError):
                verify_product(dict(self.row,trial={k:v for k,v in self.trial.items() if k!=key}),bm.MODE,digest)
        invalid=dict(h08SavedX='0,105',bm03Bound='ok',bm02Initial='3/0/0',bm02Cut='ok',bm02Preview='ok',
                     bm02Bound='threaded',bm02Rim='35,30,6.8/90,30,5',bm02SheetMm='297x210',
                     bm02DxfSha256='d'*64,bm02DrawingSha256=self.trial['partHash'],bm02PdfSha256='A'*64)
        for prefix in ('bm02Work','bm02Saved'):
            invalid.update({prefix+k:v for k,v in dict(X='0,35,90,250',Y='0,30',Threads='1',Sections='1',
                Printed1='<MOD-DIAM>6.81贯穿',Marks='M6:THRU,M8:THRU',References='',Remaining='0/1',XRefs='E/S/E',YRefs='E/E').items()})
        for key,value in invalid.items():
            with self.subTest(key=key),self.assertRaises(ValueError):
                verify_product(dict(self.row,trial={**self.trial,key:value}),bm.MODE,digest)

    def test_drawing_must_keep_original_and_repeat_without_changes(self):
        for mode in (bm.DRAWING,bm.TAP_DRAWING):
            self.configure(mode)
            digest=self.row['engineerHash']
            verify_product(self.row,mode,digest)
            for key in self.trial:
                with self.subTest(mode=mode,missing=key),self.assertRaises(ValueError):
                    verify_product(dict(self.row,trial={k:v for k,v in self.trial.items() if k!=key}),mode,digest)
            changes=dict(entryPoint='SLDPRT',bm02Initial='3/0/0',bm02KeptX='0,35,95',bm02Input='changed',
                         bm02Repeat='duplicated',bm02InputSha256=self.trial['bm02DrawingSha256'],
                         bm02Preview='yes',bm02OpenLock='invalid')
            for key,value in changes.items():
                with self.subTest(mode=mode,key=key),self.assertRaises(ValueError):
                    verify_product(dict(self.row,trial={**self.trial,key:value}),mode,digest)

    def test_suppressed_feature_cannot_return_as_a_hole(self):
        for mode in bm.SUPPRESSED:
            self.configure(mode)
            for k,v in dict(bm02Suppressed='170/90/10',bm02Rim='35,30,5/90,30,6.8/170,90,12',
                            bm02SavedX='0,35,90,170',bm02WorkY='0,30,90,150',
                            bm02WorkMarks='D5:THRU,D6.8:THRU,D12:THRU').items():
                with self.subTest(key=k,mode=mode),self.assertRaises(ValueError):
                    verify_product(dict(self.row,trial={**self.trial,k:v}),mode,self.row['engineerHash'])

    def test_depth_requires_both_depths_and_a_section_on_each_read(self):
        for mode in bm.DEPTH:
            self.configure(mode)
            def check(**edits):
                verify_product(dict(self.row,trial=dict(self.trial,**edits)),mode,self.row['engineerHash'])
            check()
            for key,wrong in dict(bm02WorkPrinted0='M8:Z25',bm02SavedPrinted1='M8:Z20/D6.8:Z16/TIP118',
                    bm02SavedRemaining='0/5',bm02WorkFace='both',bm02SavedViews='3',bm02Reopened='3',
                    bm02WorkSections='0',bm02SavedSections='0',bm02TapDesign='M8x1.25-6H:25/M8x1.25-6H:20',
                    bm02WorkSegments='1/1',bm02SavedThickness='15').items():
                with self.subTest(mode=mode,key=key),self.assertRaises(ValueError):
                    check(**{key:wrong})

    def test_mode_cannot_be_reassigned(self):
        for mode in bm.MODES:
            self.configure(mode)
            for other in bm.MODES:
                if mode==other:
                    continue
                with self.subTest(mode=mode,other=other),self.assertRaises(ValueError):
                    verify_product(dict(self.row,mode=other),other,self.row['engineerHash'])

    def test_archive_before_pdf_and_inventory_after_pdf_only(self):
        for mode in bm.MODES:
            with self.subTest(mode=mode):
                self.configure(mode)
                self.check_archive(mode)

    def check_archive(self,mode):
        with TemporaryDirectory() as tmp,patch.object(bm,'ROOT',Path(tmp)),\
                patch.dict(os.environ,SW_TEST_HOST='win10'),patch.object(bm.subprocess,'run') as scp,\
                patch.object(bm.subprocess,'check_output',return_value=(h07.A3 if mode in bm.DEPTH+bm.COMPOUND else h07.A4).encode()),\
                patch.object(bm,'check_pdf',side_effect=ValueError('bad PDF')) as printed:
            stage=Path(tmp)/'stage'
            out=stage/'acceptance'/mode
            out.mkdir(parents=True)
            (stage/'SWPlateAssistant.dll').write_bytes(b'dll')
            (stage/'templates.json').write_bytes(b'templates')
            raw=json.dumps(self.row).encode()
            (out/'result.json').write_bytes(raw)
            folder='reports/runs/'+mode+'-'+self.row['runId']
            run=Path(tmp)/folder
            run.mkdir(parents=True)
            (run/'output.log').write_bytes(raw)
            (out/'controller.log').write_text('Trial evidence: '+folder+'\n')
            fixture=self.trial['fixtureId']
            dest=out/fixture
            manifest=out/'features.json'
            def transfer(cmd,**kwargs):
                self.assertEqual(cmd[0],'scp')
                name=cmd[-1].relative_to(next(p for p in cmd[-1].parents if p.name==fixture)).as_posix()
                self.assertEqual(cmd[-2],f'win10:AppData/Local/SWOffline/fixtures/{fixture}/{name}')
                cmd[-1].write_bytes(self.files[name])
            scp.side_effect=transfer
            def audit(fetch=False):
                return bm.audit(stage,out,fetch=fetch,mode=mode)
            with patch.dict(os.environ,SW_TEST_HOST='win11'),self.assertRaises(ValueError):
                audit(True)
            with self.assertRaises(ValueError):
                bm.audit(stage,out,fetch=True,mode=bm.MODE if mode==bm.TAP_MODE else bm.TAP_MODE)
            scp.assert_not_called()
            with self.assertRaisesRegex(ValueError,'bad PDF'):
                audit(True)
            printed.assert_called_once_with(b'pdf',mode)
            self.assertFalse(manifest.exists())
            self.assertTrue((dest/(bm.STEM+'.pdf')).exists())
            printed.side_effect=None
            self.assertEqual(audit(),dest)
            inventory=json.loads(manifest.read_bytes())
            thickness=25 if mode in bm.DEPTH else 10 if mode in bm.THIN else 15
            self.assertEqual(inventory['stock'],[250,150,thickness])
            if mode in bm.COMPOUND:
                self.assertEqual(inventory['case'],'TC-TAP-04')
            elif mode in bm.THIN:
                self.assertEqual(inventory['case'],'TC-TAP-03')
                self.assertEqual(inventory['wizardAtX90'],'M8:blind:10/15')
            elif mode in bm.SUPPRESSED:
                self.assertEqual(inventory['case'],'TC-ERR-03')
                self.assertEqual(inventory['suppressed'],[dict(x=170,y=90,diameter=12)])
            else:
                self.assertEqual(inventory['case'],'TC-TAP-02' if mode in bm.DEPTH else 'TC-TAP-05' if mode in bm.LH+bm.FINE else 'TC-ERR-01')
                self.assertNotIn('suppressed',inventory)
            self.assertEqual(inventory['files'],{name:sha256(buf).hexdigest() for name,buf in self.files.items()})
            self.assertEqual(len(inventory['features']),2)
            first=(8.5,'M10-LH',1.5) if mode in bm.LH else (5,'M6',1)
            expected=((8.8,'M10X1.25',1.25),(10.5,'M12X1.5',1.5)) if mode in bm.FINE else (first,(6.8,'M8',1.25))
            if mode in bm.DEPTH:
                expected=((6.8,"M8",1.25),)*2
            if mode in bm.COMPOUND:
                expected=((5,"M6",1),)*2
            for row,x,(d,t,p) in zip(inventory['features'],(35,90),expected):
                thread=dict(designation=t,pitch=p,tolerance='6H',depth=thickness) if mode in bm.TAPPED else None
                if mode in bm.LH:
                    thread.update(hand='LH' if x==35 else 'RH')
                if mode in bm.DEPTH and x==90:
                    thread['depth']=16
                    self.assertEqual(row,dict(type='blind-hole',view='front',semantic='thread',thread=thread,
                        geometry=dict(x=90,y=30,diameter=6.8,depth=20,through=False,tipAngle=118,
                                      fullDepth=22.042926,remaining=2.957074)))
                    continue
                geometry=dict(x=x,y=30,diameter=d,depth=thickness,through=True,remaining=0)
                if mode in bm.COMPOUND:
                    thread['depth']=14 if x==35 else 10
                    geometry['entry']=(dict(type='chamfer',diameter=7,angle=45,depth=1) if x==35 else
                                       dict(type='protective-counterbore',diameter=10,depth=5))
                self.assertEqual(row,dict(type='through-hole',view='front',semantic='thread' if thread else 'plain',
                                          thread=thread,geometry=geometry))
            self.assertEqual(audit(),dest)
            with self.assertRaises(ValueError):
                audit(True)
            self.assertEqual(scp.call_count,len(self.files))
            if mode in bm.DRAWINGS:
                source=dest/'demo.SLDDRW'
                source.rename(dest/'wrong.SLDDRW')
                with self.assertRaisesRegex(ValueError,'archive layout'):
                    audit()
                (dest/'wrong.SLDDRW').rename(source)
                source.write_bytes((dest/(bm.STEM+'.SLDDRW')).read_bytes())
                with self.assertRaisesRegex(ValueError,'bm02InputSha256'):
                    audit()
                source.write_bytes(self.files['demo.SLDDRW'])
            for name,content in self.files.items():
                (dest/name).write_bytes(b'changed')
                with self.assertRaises(ValueError):
                    audit()
                (dest/name).write_bytes(content)
            manifest.write_bytes(b'changed')
            with self.assertRaisesRegex(ValueError,'inventory'):
                audit()
            (run/'output.log').write_bytes(b'changed')
            with self.assertRaisesRegex(ValueError,'run evidence'):
                audit()
