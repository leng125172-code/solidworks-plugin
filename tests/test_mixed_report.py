"""Check evidence of the two workflows independently using local fixtures."""
import json
from pathlib import Path
import unittest

from check_mixed import check_pdf, check_report


class MixedReport(unittest.TestCase):
    folder = Path(__file__).resolve().parents[1] / 'reports'

    def test_delivery_evidence(self):
        report = json.loads((self.folder / 'mixed.log').read_text(encoding='utf-8-sig'))
        check_report(report)
        for key in ('switched', 'closedDraft', 'beforeDatum', 'draftDimensions', 'draftDiscard', 'delivery',
                    'coordinateGuard', 'coordinateViews', 'sideHidden', 'holeScales', 'combinedViews', 'draftSource', 'source'):
            with self.subTest(key=key), self.assertRaises(ValueError):
                check_report({**report, 'trial': {**report['trial'], key: 'not tested'}})

        for key in ('draftPair','draftReopen','existingOutput'):
            with self.subTest(key=key), self.assertRaises(ValueError):
                check_report({**report,'trial':{**report['trial'],key:'saved'}})

    def test_swapped_outputs_are_rejected(self):
        for name, with_holes in [('legacy-single-view/draft.pdf', True), ('combined.pdf', False)]:
            with self.subTest(name=name), self.assertRaises(ValueError):
                check_pdf(self.folder / name, with_holes)

    def test_incomplete_shutdown_is_rejected(self):
        report=json.loads((self.folder / 'mixed.log').read_text(encoding='utf-8-sig'))
        check_report(report)
        for key,bad in [('eventCheck','unavailable'),('eventCheck','fault'),
                        ('faults',[{'event':1000}]),('remainingPids',[101]),
                        ('beforeClose',1),('beforeUnload',False),
                        ('detachedAt',report['finishedAt']),('closeRequestedAt',report['startedAt']),
                        ('observedAt',report['finishedAt'])]:
            with self.subTest(field=key,value=bad), self.assertRaises(ValueError):
                check_report({**report,key:bad})

    def test_draft_only_cannot_prove_full_run(self):
        report=json.loads((self.folder / 'draftonly.log').read_text(encoding='utf-8-sig'))
        check_report(report,'draftonly')
        for field,bad in [('sideGuard','H21'),('sideSource','changed'),('sideDelivery','saved')]:
            trial=dict(report['trial'])
            trial.pop(field)
            with self.subTest(missing=field), self.assertRaises(ValueError):
                check_report({**report,'trial':trial},'draftonly')
            with self.subTest(wrong=field), self.assertRaises(ValueError):
                check_report({**report,'trial':{**trial,field:bad}},'draftonly')
        with self.assertRaises(ValueError):
            check_report({**report,'mode':'mixed'})
        with self.assertRaises(ValueError):
            check_report({**report,'trial':{**report['trial'],'existingX':'present'}},'draftonly')
