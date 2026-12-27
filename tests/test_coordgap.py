"""Reject incomplete UI, retry or post-exit evidence."""
import unittest
from datetime import datetime, timedelta, timezone

from check_coordgap import verify


class GapEvidence(unittest.TestCase):
    def setUp(self):
        self.trial=dict(stage='passed',fixtureId='b'*32,beforeDatum='unchanged',gapOutput='no-delivery',
                        gapX='C01-30mm',gapY='C01-35mm',gapPair='C01-25-40mm',gapDuplicate='C02-X')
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

    def test_gaps(self):
        verify(self.row)
        for key in self.trial:
            with self.subTest(field=key),self.assertRaises(ValueError):
                verify(dict(self.row,trial={**self.trial,key:'wrong'}))
        for key,value in [('gapInputsOnly',False),('remaining',1),('monitorPids',[9]),
                          ('errorReport',True),('monitorCorePercent',60),('unloaded',False)]:
            with self.subTest(field=key),self.assertRaises(ValueError):
                verify({**self.row,key:value})
