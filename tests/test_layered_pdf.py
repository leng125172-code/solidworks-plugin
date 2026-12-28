"""Synthetic PDF checks. These tests never contact CAD or a remote host."""
from pathlib import Path
import tempfile
import subprocess
import unittest
from unittest.mock import patch

from layered_pdf import anchors, collect, match, page_words
from test_layered_report import artifacts, sample


class PairPdf(unittest.TestCase):
    def setUp(self):
        self.data=sample('layeredpair')
        self.trial=self.data['trial']
        self.rows=anchors(self.trial)
        temp=tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root=Path(temp.name)
        self.run=self.root/'runs'/('layeredpair-'+self.data['runId'])
        self.folder=self.run/'pair'
        self.folder.mkdir(parents=True)
        _,pdf,drawing=artifacts()
        self.pdf=self.folder/'demo-复核.pdf'
        self.pdf.write_bytes(pdf)
        (self.folder/'demo-复核.SLDDRW').write_bytes(drawing)
        self.words=page_words(self.pdf)

    def test_cache_is_verified(self):
        with patch('layered_pdf.subprocess.run',wraps=subprocess.run) as calls:
            self.assertEqual(collect(self.root,self.data),60)
            self.pdf.write_bytes(self.pdf.read_bytes()+b' ')
            with self.assertRaisesRegex(ValueError,'mismatch pdf'):
                collect(self.root,self.data)
            self.assertTrue(all(c.args[0][0]=='pdftotext' for c in calls.call_args_list))

    def test_wrong_drawing_no_archive(self):
        self.folder.rename(self.run/'old')
        def copy(cmd,**_):
            Path(cmd[-1]).write_bytes(self.pdf_content if cmd[-1].endswith('.pdf') else b'wrong revision')
        self.pdf_content=artifacts()[1]
        with patch('layered_pdf.subprocess.run',side_effect=copy):
            with self.assertRaisesRegex(ValueError,'mismatch SLDDRW'):
                collect(self.root,self.data)
        self.assertFalse(self.folder.exists())

    def test_pdf_text_changes(self):
        for needle,wrong in [('75','64.61'),('100','94'),('4-R4贯穿','4-R4'),('30°','30'),('(10)','10'),('160','16')]:
            index=next(i for i,(label,_) in enumerate(self.words) if label==needle)
            label,(a,b,c,d)=self.words[index]
            for replacement in ([],[(wrong,(a,b,c,d))],[(label,(a+4,b,c+4,d))],[self.words[index]]*2):
                with self.subTest(needle=needle,change=replacement),self.assertRaises(ValueError):
                    match(self.words[:index]+replacement+self.words[index+1:],self.rows)

    def test_leader_text_split(self):
        i=next(i for i,(s,_) in enumerate(self.words) if s=='4-R4贯穿')
        a,b,c,d=self.words[i][1]
        parts=[('4-R4',(a,b,(a+c)/2,d)),('贯穿',((a+c)/2,b,c,d))]
        self.assertEqual(match(self.words[:i]+parts+self.words[i+1:],self.rows),60)

    def test_shared_error_in_both_files(self):
        for old,new in [('75','64.60769515'),('100','94'),('33','31'),('13','113'),('60°','30°')]:
            trial=dict(self.trial)
            fields=trial['layeredText'].split('|')
            i=next(i for i,row in enumerate(fields) if row.endswith(','+old))
            fields[i]=fields[i].rsplit(',',1)[0]+','+new
            trial['layeredText']='|'.join(fields)
            with self.subTest(label=old),self.assertRaises(ValueError):
                anchors(trial)

    def test_old_end_coordinates_with_new_center_flag(self):
        fields=self.trial['layeredText'].split('|')
        old={'75':'64.61','100':'94'}
        for i,row in enumerate(fields):
            key,label=row.rsplit(',',1)
            if key.startswith('M,') and label in old:
                fields[i]=key+','+old[label]
        with self.assertRaisesRegex(ValueError,'wrong design labels M'):
            anchors(dict(self.trial,layeredText='|'.join(fields)))

    def test_invalid_reopen_evidence(self):
        text=self.trial['layeredText']
        for value in [text.replace('(11)','11'),text.replace('M,39.000','S,39.000'),
                      text.replace('39.000','NaN'),text.replace('4-R4贯穿','4-R5贯穿')]:
            with self.assertRaises(ValueError):
                anchors(dict(self.trial,layeredText=value))
