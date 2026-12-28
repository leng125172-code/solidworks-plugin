"""Synthetic in-memory reports and temporary PDF fixtures, never CAD evidence."""
from pathlib import Path
import tempfile
import unittest

import cairo

from check_mixed import check_pdf, check_report
from test_channel_report import sample as session


def sample(mode):
    report = session(mode)
    trial = dict(stage='passed', seedX='created', switched='protected', closedDraft='retained',
                 beforeDatum='unchanged', draftDimensions='16', draftDiscard='clean',
                 coordinateGuard='H21', delivery='absent', draftSource='unchanged',
                 coordinateViews='16+1+0', holeScales='2/2/0.8', sideHidden='1', isoInitial='1')
    if mode == 'mixed':
        trial.update(protected='8', existingX='present', missingY='created', clear='True',
                     count='18', combinedViews='preserved', mismatch='review', reviewed='19',
                     findings='0', diameter3='6', diameter5='1', source='unchanged')
    elif mode == 'draftonly':
        trial.update(sideGuard='V17', sideSource='unchanged', sideDelivery='no-copy-or-export')
    else:
        raise ValueError(mode)
    report['trial'] = trial
    return report


def write_sheet(path, with_holes):
    """Text-only coordinates, with optional hole notes for the Poppler checks."""
    surface = cairo.PDFSurface(str(path), 600, 500)
    ctx = cairo.Context(surface)
    ctx.select_font_face('Noto Sans CJK SC')
    ctx.set_font_size(12)

    def label(x, y, text):
        ctx.move_to(x, y)
        ctx.show_text(str(text))

    label(200, 40, 80)
    for i, value in enumerate((0, 20, 25, 30, 35, 40, 45)):
        label(50 + 55*i, 440, value)
        label(440, 390 - 40*i, value)
    label(440, 110, 50)
    if with_holes:
        label(90, 100, '5  贯穿')
        label(240, 100, '6x3  贯穿')
    surface.finish()


class MixedReport(unittest.TestCase):
    def test_delivery_evidence(self):
        report = sample('mixed')
        check_report(report)
        for key in ('switched', 'closedDraft', 'beforeDatum', 'draftDimensions', 'draftDiscard', 'delivery',
                    'coordinateGuard', 'coordinateViews', 'sideHidden', 'holeScales', 'combinedViews', 'draftSource', 'source'):
            with self.subTest(key=key), self.assertRaises(ValueError):
                check_report({**report, 'trial': {**report['trial'], key: 'not tested'}})

    def test_coordinate_only_must_never_publish(self):
        for mode in ('mixed', 'draftonly'):
            report = sample(mode)
            for key, value in [('draftPair', 'saved'), ('draftReopen', '16'),
                               ('existingOutput', 'protected'), ('delivery', 'published'),
                               ('coordinateGuard', 'V17')]:
                trial = {**report['trial'], key: value}
                with self.subTest(mode=mode, key=key), self.assertRaises(ValueError):
                    check_report({**report, 'trial': trial}, mode)

    def test_swapped_outputs_are_rejected(self):
        with tempfile.TemporaryDirectory() as folder:
            for name, with_holes in [('draft.pdf', False), ('combined.pdf', True)]:
                path = Path(folder) / name
                write_sheet(path, with_holes)
                check_pdf(path, with_holes)
                with self.subTest(name=name), self.assertRaisesRegex(ValueError, 'hole quantity and diameter'):
                    check_pdf(path, not with_holes)

    def test_incomplete_shutdown_is_rejected(self):
        report=sample('mixed')
        check_report(report)
        for key,bad in [('eventCheck','unavailable'),('eventCheck','fault'),
                        ('faults',[{'event':1000}]),('remainingPids',[101]),
                        ('beforeClose',1),('beforeUnload',False),
                        ('detachedAt',report['finishedAt']),('closeRequestedAt',report['startedAt']),
                        ('observedAt',report['finishedAt'])]:
            with self.subTest(field=key,value=bad), self.assertRaises(ValueError):
                check_report({**report,key:bad})

    def test_draft_only_cannot_prove_full_run(self):
        report=sample('draftonly')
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


if __name__ == "__main__":
    unittest.main()
