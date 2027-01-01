"""Exercise TC-SLOT-03 receipt and PDF rejection offline. No CAD evidence generated."""
import unittest

from check_notch import check_notch_pdf, check_words, verify_delivery, verify_scale_marks, width_hit


class NotchMenu(unittest.TestCase):
    def receipt(self,drawing):
        trial=dict(stage='passed',entryPoint='SLDDRW' if drawing else 'SLDPRT',draftPair='saved',
                   commandIds='51,52,53',fixtureId='c'*32,notchReopened='3',notchSource='unchanged',notchGeometry='verified',
                   notchReviewButton='available',notchDelivery='SLDDRW+PDF',notchFormats='default',
                   notchSheetMm='420x297',notchDatumPrompt='verified',notchSavePrompt='verified',
                   partHash='1'*64,notchDrawingSha256='2'*64,notchPdfSha256='3'*64)
        if drawing:
            trial.update(notchInput='unchanged',notchInitial='4/0/0',notchKeptX='0,48,67',
                         notchRepeat='unchanged',notchOpenLock='absent',notchInputSha256='4'*64)
        for prefix in ('notchWork','notchSaved'):
            trial.update({prefix+k:v for k,v in dict(X='0,48,67',Y='0,125,130',Views='3',Scale='1:1',
                         Marks='10/33/Through,10/33/Through,10/33/Through,10/33/Through',
                         References='verified').items()})
        return dict(mode='engnotchdrawing' if drawing else 'engnotchpart',runId='a'*32,
                    commandIds='51,52,53',probeHash='B'*64,inputPolicy='dedicated-win10',
                    detachedAt='2027-01-01T00:00:00+08:00',closeMethod='WM_CLOSE',
                    moduleBeforeLoad=False,templateHash='C'*64,notchFilesVerified=True,trial=trial)

    def test_required_fields(self):
        for drawing in (False,True):
            row=self.receipt(drawing)
            mode=row['mode']
            verify_delivery(row,mode)
            for key in row:
                with self.subTest(mode=mode,key=key),self.assertRaises(ValueError):
                    verify_delivery({k:v for k,v in row.items() if k!=key},mode)
            for key in row['trial']:
                with self.subTest(mode=mode,key=key),self.assertRaises(ValueError):
                    verify_delivery(dict(row,trial={k:v for k,v in row['trial'].items() if k!=key}),mode)

    def test_wrong_entry_or_reused_evidence(self):
        for drawing in (False,True):
            row=self.receipt(drawing)
            mode=row['mode']
            with self.assertRaises(ValueError):
                verify_delivery(row,self.receipt(not drawing)['mode'])
            for key,value in dict(notchFilesVerified=1,arcslotFilesVerified=True,moduleBeforeLoad=True,
                                  beforeRegister=0,failedAt=mode,inputChanged=False,inputPolicy='win11',
                                  probeHash='b'*64,runId=row['trial']['fixtureId']).items():
                with self.subTest(mode=mode,key=key),self.assertRaises(ValueError):
                    verify_delivery({**row,key:value},mode)
            for key,value in dict(notchSavedScale='1:2',notchWorkScale='0:1',notchWorkMarks='10/33/Through',notchSavedX='0,75',notchSavedY='0,130,125',
                                  notchWorkViews='4',notchSavedReferences='missing',notchSource='changed',
                                  notchSavedMarks=row['trial']['notchSavedMarks'].replace('/33/','/28/',1),
                                  notchInitial='3/0/0',notchKeptX='0,75',notchRepeat='changed',
                                  notchOpenLock='unknown',notchInputSha256='1'*64,notchSheetMm='297x210',
                                  notchPdfSha256='2'*64,partHash='1'*63,arcslotSource='unchanged',
                                  bm02Bound='ok',h07WorkViews='3',notchCheck='G53',deliveryBlocked=False,
                                  notchGeometry='unknown',notchIssue='S01',notchWorkReviewCount='17/1',
                                  notchWorkReviewIssues='other',notchRetained='unconfirmed-command',
                                  draftDiscard='clean',commandIds='1,2,3').items():
                with self.subTest(mode=mode,key=key),self.assertRaises(ValueError):
                    verify_delivery(dict(row,trial={**row['trial'],key:value}),mode)


class NotchPdf(unittest.TestCase):
    rows=(('150','16','0','125','130','10 贯穿','10.00 贯穿','33','33'),
          ('160','0.00','48','67','10 贯穿','10,0 贯穿','33','33'))

    def test_required_marks(self):
        words=[(s,(i*60,j*100,i*60+50,j*100+10)) for j,row in enumerate(self.rows) for i,s in enumerate(row)]
        check_words(words)
        for i,word in enumerate(words):
            with self.subTest(omitted=i),self.assertRaises(ValueError):
                check_words(words[:i]+words[i+1:])
            with self.subTest(duplicate=i),self.assertRaises(ValueError):
                check_words(words+[word])
        for extra in ('A-A','R5','4×R5','贯穿'):
            with self.subTest(extra=extra),self.assertRaises(ValueError):
                check_words(words+[(extra,(0,0,6,6))])
        with self.assertRaisesRegex(ValueError,'coincident'):
            check_words(words[:-1]+[words[-2]])

    def pdf(self,rows,stroke,size=8):
        # Text-only and vector-only operators match the exporter's single
        # BT/ET layout. This is an in-memory parser test, not a drawing.
        import pymupdf
        with pymupdf.open() as doc:
            page=doc.new_page(width=800,height=842)
            page.insert_text((30,50),'10 贯穿',fontname='china-s',fontsize=8)
            content=[f'BT /china-s {size} Tf']
            for j,row in enumerate(rows):
                matrix='0 1 -1 0' if j else '1 0 0 1'
                for i,s in enumerate(row):
                    content.append(f"{matrix} {25+i*80} {700-j*100} Tm <{s.encode('utf-16-be').hex()}> Tj")
            content.extend(['ET',stroke])
            stream,=page.get_contents()
            doc.update_stream(stream,'\n'.join(content).encode('ascii'))
            return doc.tobytes()

    def test_title_scale_matches_native_and_printed_width(self):
        title=[('比例',(995,714,1012,727)),('1:1',(997,743,1010,756))]
        width=[('150',(338,67,353,82))]
        line=((132.6,81.59),(557.8,81.59))
        verify_scale_marks(title+width,[line],'1:1')
        for labels,lines,ratio in [(title+width,[line],'1:2'),(title+width,[],'1:1'),
                                    (title+width,[line,line],'1:1'),(width,[line],'1:1'),
                                    (title+width,[((239,81.59),(451.6,81.59))],'1:1'),
                                    (title[:1]+[('1:1',(601,743,614,756))]+width,[line],'1:1'),
                                    (title+width+[('1:2',(997,743,1010,756))],[line],'1:1')]:
            with self.assertRaises(ValueError):
                verify_scale_marks(labels,lines,ratio)

    def test_pdf_strokes_and_direction(self):
        below='10 500 m 550 500 l S'
        check_notch_pdf(self.pdf(self.rows,below))
        with self.assertRaisesRegex(ValueError,'orientations'):
            check_notch_pdf(self.pdf(self.rows[::-1],below))
        with self.assertRaisesRegex(ValueError,'vectors missing'):
            check_notch_pdf(self.pdf(self.rows,''))
        for stroke in ('433 685 m 433 710 l S','335 610 m 355 610 l S'):
            with self.subTest(stroke=stroke),self.assertRaisesRegex(ValueError,'crossed'):
                check_notch_pdf(self.pdf(self.rows,stroke))

    def test_only_parallel_ends_at_measured_three_space_boundary(self):
        rows=[list(row) for row in self.rows]
        # 11 characters, each 6 pt in this test font. Both endpoint orders.
        rows[0][5]=rows[1][4]='   10 贯穿   '
        for stroke in ('405 702 m 425 702 l S','490.94 702 m 498 702 l S',
                       '343 599.94 m 343 590 l S','343 680 m 343 666 l S'):
            with self.subTest(stroke=stroke):
                check_notch_pdf(self.pdf(rows,stroke,6))
        for stroke in ('405 699 m 425 702 l S','346 590 m 343 600 l S',
                       '405 702 m 425.1 702 l S','343 680 m 343 665.9 l S',
                       '426 690 m 426 710 l S','335 665 m 355 665 l S',
                       '405 702 m 498 702 l S','343 590 m 343 680 l S',
                       '36 w 405 702 m 425 702 l S','36 w 343 680 m 343 666 l S'):
            with self.subTest(stroke=stroke),self.assertRaisesRegex(ValueError,'crossed'):
                check_notch_pdf(self.pdf(rows,stroke,6))
        for spaces in (0,1,2,4):
            rows[0][5]=rows[1][4]=' '*spaces+'10 贯穿'+' '*spaces
            for stroke in ('405 702 m 425 702 l S','343 590 m 343 600 l S'):
                with self.subTest(spaces=spaces,stroke=stroke),self.assertRaisesRegex(ValueError,'crossed'):
                    check_notch_pdf(self.pdf(rows,stroke,5))

    def test_upward_export_grid_does_not_move_the_ink(self):
        def hit(end,ink=48):
            return width_hit((0,142-end),(0,62),(0,142),(0,-1),64.095,8,1,(12,ink),.51,842)
        self.assertFalse(hit(64))
        self.assertTrue(hit(63.9))
        self.assertTrue(hit(64.01))
        self.assertTrue(hit(64,61))

    def test_measured_ink_margin_includes_half_pen(self):
        for direction in ((1,0),(0,-1)):
            a=tuple(-10*u for u in direction)
            b=(0,0)
            for gap,hit in ((1.299,True),(1.301,False)):
                padding=(gap*72/25.4+.25,45)
                with self.subTest(direction=direction,gap=gap):
                    self.assertEqual(width_hit(a,b,b,direction,55,8,1,padding,.5),hit)
