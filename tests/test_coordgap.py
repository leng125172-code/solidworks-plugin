"""Reject incomplete UI, retry or post-exit evidence."""
import unittest
from datetime import datetime, timedelta, timezone

from check_coordgap import verify


class GapEvidence(unittest.TestCase):
    def setUp(self):
        self.trial=dict(stage='passed',fixtureId='b'*32,beforeDatum='unchanged',gapEntry='SLDDRW-menu',
                        gapOutput='3-discarded-1-blocked-no-delivery',
                        gapX='repaired-X-30',gapY='repaired-Y-35',gapPair='repaired-X-25-40',gapDuplicate='C02-X')
        for key in ('gapX','gapY','gapPair'):
            self.trial[key+'Preserved']='14' if key=='gapPair' else '15'
            self.trial[key+'ValuesX']='0,20,25,30,35,40,45,80'
            self.trial[key+'ValuesY']='0,20,25,30,35,40,45,50'
            self.trial[key+'Review']='references-checked-stable-discarded'
        for key in ('gapX','gapY','gapPair','gapDuplicate'):
            self.trial[key+'Source']='unchanged-retry'
        self.row=dict(mode='coordgap',status='passed',phase='done',revision='29.5.1',trial=self.trial,
                      loaded=True,unloaded=True,closed=True,exitOk=True,exitRequested=True,
                      loadCode=0,unloadCode=0,remaining=0,exitCode=0,errorReport=False,
                      observationSeconds=10,eventCheck='clear',remainingPids=[],beforeUnload=0,beforeClose=0,
                      gapInputsOnly=True,probeCleanup=True,monitorPids=[],monitorsBefore=0,monitorCorePercent=1)
        base=datetime(2026,1,1,tzinfo=timezone.utc)
        for i,key in enumerate(('startedAt','trialEnded','unloadedAt','detachedAt','closeRequestedAt','observedAt','finishedAt')):
            self.row[key]=(base+timedelta(seconds=i*10)).isoformat()

    def test_distinct_sessions(self):
        installed=dict(self.row,mode='engcoordgap')
        verify(installed,'engcoordgap')
        with self.assertRaises(ValueError):
            verify(installed)
        with self.assertRaises(ValueError):
            verify(self.row,'engcoordgap')

    def test_stale_and_partial_evidence(self):
        for edits in [dict(gapX='C01-30mm',gapY='C01-35mm',gapPair='C01-25-40mm',gapOutput='no-delivery'),
                      dict(gapX='C01-30mm'),dict(gapPairPreserved='15'),dict(gapDuplicate='repaired-X-30'),
                      dict(gapXValuesX='0,20,25,35,35,40,45,80'),dict(gapYValuesY='0,20,25,30,40,45,50')]:
            with self.subTest(changes=edits),self.assertRaises(ValueError):
                verify(dict(self.row,trial={**self.trial,**edits}))

    def test_gaps(self):
        verify(self.row)
        for key in self.trial:
            with self.subTest(field=key),self.assertRaises(ValueError):
                verify(dict(self.row,trial={**self.trial,key:'wrong'}))
        for key,value in [('gapInputsOnly',False),('remaining',1),('monitorPids',[9]),
                          ('errorReport',True),('monitorCorePercent',60),('unloaded',False)]:
            with self.subTest(field=key),self.assertRaises(ValueError):
                verify({**self.row,key:value})
