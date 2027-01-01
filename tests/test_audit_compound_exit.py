"""Synthetic TC-TAP-04 audit receipts. No installed CAD, guest or real reports."""
from copy import deepcopy
from hashlib import sha256
import json
from pathlib import Path
import sys
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch
from zipfile import ZipFile

import audit_compound_exit as audit


def digest(data):
    return sha256(data).hexdigest()


def at(second):
    return f'2026-01-01T10:00:{second:02d}.0000000+08:00'


def wire(report):
    return json.dumps(report, indent=2).replace('\n', '\r\n').encode('ascii') + b'\r\n'


class CompoundExit(unittest.TestCase):
    def setUp(self):
        tmp = TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.root = Path(tmp.name)
        self.enterContext(patch.object(audit, 'ROOT', self.root))
        self.enterContext(patch.object(audit, 'TEMPLATE', digest(b'{}')))
        self.mode = 'engbm02compoundpart'
        self.hashes = {'package': digest(b'zip'), 'plugin': digest(b'dll'), 'probe': digest(b'probe'),
                       'template': digest(b'{}'), 'demo.SLDPRT': digest(b'part')}
        facts = dict(stage='bm02CommandError', entryPoint='SLDPRT', fixtureId='f'*32,
                     bm02Bound='tap-compound-2', bm02Source='unchanged', bm02DatumPrompt='verified',
                     bm02Blockers='H53', bm02RejectedSite='T01', bm02Rejection='pair-check-38')
        self.row = dict(facts, round=124, mode=self.mode, runId='a'*32, sha256=self.hashes,
                        result='failed-compound-attachment', productCommit='c'*40, controllerCommit='d'*40)
        commands = '41771,41770,41772'
        trial = dict(facts, commandIds=commands, partHash=self.hashes['demo.SLDPRT'],
                     error='InvalidOperationException', hr='-2146233079')
        self.report = dict(
            runId=self.row['runId'], trial=trial, commandIds=commands, mode=self.mode,
            revision='29.5.1', phase='done', status='failed', failedAt=self.mode, line=327,
            hresult=-2146233087, inputPolicy='dedicated-win10', session=1, process=13,
            frameReady=True, loaded=True, unloaded=True, preloaded=False, installModule=True,
            moduleBeforeLoad=False, loadCode=0, unloadCode=0, beforeUnload=0, beforeClose=0,
            templateHash=self.hashes['template'].upper(), probeHash=self.hashes['probe'].upper(),
            engineerHash=self.hashes['plugin'].upper(), monitorsBefore=0, monitorDuringClose=None,
            monitorSamples=[dict(pid=17, started=at(1), at=at(i), cpu=i/100) for i in (2, 7, 12)],
            monitorCorePercent=1.0, startedAt=at(0), trialEnded=at(15), unloadedAt=at(16),
            detachedAt=at(17), closeRequestedAt=at(18), observedAt=at(19), finishedAt=at(29),
            observationSeconds=10, closeMethod='WM_CLOSE', closed=True, exitRequested=True,
            exitOk=True, exitCode=0, errorReport=False, eventCheck='clear', remaining=0,
            remainingPids=[], monitorPids=[], probeCleanup=True)
        self.hashes['receipt'] = digest(wire(self.report))

    def validate(self, report, row=None, raw=None):
        # Recompute the outer digest so tampering must fail a deeper check.
        raw = wire(report) if raw is None else raw
        row = self.row if row is None else row
        return audit.validate(dict(row, sha256=dict(row['sha256'], receipt=digest(raw))), raw)

    def diagnostic(self, code, site, detail, result):
        fields = dict(bm02Blockers=code, bm02RejectedSite=site, bm02Rejection=detail)
        report = dict(self.report, trial=dict(self.report['trial'], **fields))
        return self.validate(report, dict(self.row, result=result, **fields))

    def match_failure(self):
        self.row['result'] = 'failed-compound-match'
        for obj in (self.row, self.report['trial']):
            obj['bm02Blockers'] = 'B14'
            del obj['bm02RejectedSite'], obj['bm02Rejection']
        self.hashes['receipt'] = digest(wire(self.report))

    def test_b14_requires_missing_properties_in_both_records(self):
        self.match_failure()
        pin = self.validate(self.report)
        self.assertEqual(pin['bm02Blockers'], 'B14')
        for field in ('bm02RejectedSite', 'bm02Rejection'):
            self.assertNotIn(field, pin)
            for value in (None, '', 'absent', 'T01', 'pair-check-38'):
                with self.subTest(field=field, value=value):
                    with self.assertRaisesRegex(ValueError, 'schema mismatch'):
                        self.validate(self.report, dict(self.row, **{field: value}))
                    trial = dict(self.report['trial'], **{field: value})
                    with self.assertRaisesRegex(ValueError, 'schema mismatch'):
                        self.validate(dict(self.report, trial=trial))
        for result in ('failed-compound-layout', 'failed-compound-attachment', 'passed'):
            with self.subTest(result=result), self.assertRaisesRegex(ValueError, 'unexpected result'):
                self.validate(self.report, dict(self.row, result=result))
        for code in ('B18', 'H53', 'B14/B18'):
            with self.subTest(code=code), self.assertRaises(ValueError):
                self.validate(self.report, dict(self.row, bm02Blockers=code))
        for field, value in [('bm02Delivery', 'saved'), ('bm02Source', 'changed')]:
            with self.subTest(field=field), self.assertRaises(ValueError):
                self.validate(dict(self.report, trial=dict(self.report['trial'], **{field: value})))

    def test_b14_cli_requires_both_absences_acknowledged(self):
        self.match_failure()
        self.stage()
        self.assertTrue(audit.audit().endswith(":B14:absent:absent'"))
        for args in ([], ['absent'], ['T01', 'absent'], ['absent', 'pair-check-1'], ['Absent', 'absent']):
            with self.subTest(args=args), patch.object(sys, 'argv', self.argv[:-2]+args), self.assertRaisesRegex(
                    ValueError, 'independently reviewed'):
                audit.audit()

    def test_h53_boundaries_and_result(self):
        for i in range(1, 55):
            result = 'failed-compound-selection' if i == 24 else 'failed-compound-attachment'
            pin = self.diagnostic('H53', 'T02', f'pair-check-{i}', result)
            self.assertEqual(pin['bm02Rejection'], f'pair-check-{i}')
        metrics = '11000,30,320,3500,230,-4250,3500,-4510,-490'
        self.diagnostic('H53','T01','pair-check-40/rows-'+metrics,'failed-compound-attachment')
        for detail in ('pair-check-40/rows-0', 'pair-check-40/rows-'+metrics+',0',
                       'pair-check-39/rows-'+metrics, 'pair-check-40/rows-'+metrics.replace('30,','bad,'),
                       'pair-check-0', 'pair-check-55', 'pair-check-01', 'pair-check-38\n',
                       'Rim-1/neighbor-0/below-1/aim-0'):
            with self.subTest(detail=detail), self.assertRaisesRegex(ValueError, 'unknown H53'):
                self.diagnostic('H53', 'T01', detail, self.row['result'])
        with self.assertRaisesRegex(ValueError, 'unexpected H53 result'):
            self.diagnostic('H53', 'T01', 'pair-check-38', 'failed-compound-layout')

    def test_b18_requires_ordered_known_obstacles_and_location(self):
        result = 'failed-compound-layout'
        layout = 'Rim-3/View-1/neighbor-0/below-3/aim-1'
        trace = '/tip-4/8/4/3/-11,23,17,32/-11,23/23/refresh-2/11,-2/-11,23'
        for site, detail in [('T01', layout), ('T02', layout+trace)]:
            pin = self.diagnostic('B18', site, detail, result)
            self.assertEqual((pin['bm02Blockers'], pin['bm02RejectedSite'], pin['bm02Rejection']),
                             ('B18', site, detail))
        for code, site, detail in [('B18', 'T03', layout), ('B18/H53', 'T01', layout),
                                   ('B18', 'T01', 'pair-check-38'), ('B18', 'T02', layout+'/unknown'),
                                   ('B18', 'T01', 'View-1/'+layout), ('B18', 'T01', 'Rim-1/'+layout),
                                   ('B18', 'T01', layout+trace.replace('refresh-2', 'refresh-3'))]:
            with self.subTest(code=code, site=site, detail=detail), self.assertRaises(ValueError):
                self.diagnostic(code, site, detail, result)

    def test_desktop_error_site_is_controller_specific(self):
        for n, expected, shifted in ((132,327,329),(133,329,327)):
            row = dict(self.row, round=n)
            self.validate(dict(self.report, line=expected), row)
            with self.assertRaisesRegex(ValueError, 'unexpected line'):
                self.validate(dict(self.report, line=shifted), row)

    def test_historical_rounds_require_embedded_pin(self):
        for n in (84, 117, 120, 123):
            with self.subTest(n=n), self.assertRaisesRegex(ValueError, 'historical run'):
                self.validate(self.report, dict(self.row, round=n))
        self.validate(self.report, dict(self.row, round=124))

    def test_host_digest_guest_digest_and_wire_tokens(self):
        raw = wire(self.report)
        with self.assertRaisesRegex(ValueError, 'receipt or candidate hash'):
            audit.validate(self.row, raw+b' ')
        guest = dict(self.report)
        del guest['probeCleanup']
        expected = digest(json.dumps(guest, separators=(',', ':')).encode()).upper()
        self.assertEqual(audit.validate(self.row, raw)['guestReceipt'], expected)
        self.assertNotEqual(digest(raw).upper(), expected)
        # Equivalent decoded data but different raw number, string or last member.
        moved = wire(dict(probeCleanup=True, **guest))
        for changed in (raw.replace(b'1.0,', b'1.00,'), raw.replace(b'"H53"', br'"\u004853"'), moved):
            self.assertEqual(json.loads(changed), self.report)
            with self.assertRaisesRegex(ValueError, 'guest digests disagree'):
                self.validate(self.report, raw=changed)
        duplicate = raw.replace(b'"trial": {', b'"trial": {"bm02Source":"changed",')
        with self.assertRaisesRegex(ValueError, 'duplicate JSON field'):
            self.validate(self.report, raw=duplicate)

    def test_rehashed_identity_source_status_and_exit_changes(self):
        bad = dict(runId='1'*32, mode='engbm02compounddrawing', inputPolicy='shared', status='passed',
                   failedAt='close', eventCheck='failed', engineerHash='0'*64, templateHash='0'*64,
                   probeHash='0'*64, closed=False, exitOk=1, errorReport=True, exitCode=False,
                   beforeClose=1, beforeUnload=1, unloadCode=1, remaining=1, monitorPids=[17],
                   remainingPids=[13], probeCleanup=False, bm02FilesVerified=True,
                   monitorDuringClose=0, finishedAt=at(28), detachedAt=at(20), observationSeconds=9)
        for field, value in bad.items():
            with self.subTest(field=field), self.assertRaises(ValueError):
                self.validate(dict(self.report, **{field: value}))
        for field, value in dict(stage='passed', entryPoint='SLDDRW', bm02Source='changed',
                                 bm02Blockers='B18', bm02RejectedSite='T02', bm02Rejection='pair-check-1',
                                 partHash='0'*64, fixtureId='1'*32, bm02Delivery='saved',
                                 bm02PdfSha256='0'*64, bm02DrawingSha256='0'*64).items():
            with self.subTest(field=field), self.assertRaises(ValueError):
                self.validate(dict(self.report, trial=dict(self.report['trial'], **{field: value})))

    def test_monitor_identity_interval_cpu_and_threshold(self):
        for index, field, value in [(1, 'pid', 18), (1, 'started', at(2)), (1, 'at', at(2)),
                                    (2, 'at', at(16)), (2, 'at', at(10)), (2, 'cpu', 0.01),
                                    (1, 'cpu', True), (1, 'extra', 0)]:
            changed = deepcopy(self.report)
            changed['monitorSamples'][index][field] = value
            if value == at(10):
                changed['monitorCorePercent'] = 1.25  # consistent CPU over only eight seconds
            with self.subTest(index=index, field=field, value=value), self.assertRaises(ValueError):
                self.validate(changed)
        for fields in (dict(process=17), dict(monitorSamples=self.report['monitorSamples'][:2]),
                       dict(monitorCorePercent=1.001)):
            with self.subTest(fields=fields), self.assertRaises(ValueError):
                self.validate(dict(self.report, **fields))
        hot = deepcopy(self.report)
        hot['monitorSamples'][-1]['cpu'] = 5.02
        hot['monitorCorePercent'] = 50
        with self.assertRaisesRegex(ValueError, 'invalid monitor CPU'):
            self.validate(hot)

    def stage(self):
        """Build a self-contained failed run, including the two package copies."""
        def put(name, data):
            path = self.root/name
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_bytes(data)
            return path

        bundle = Path('reports/engineer-demo')
        run = f"reports/runs/{self.mode}-{self.row['runId']}"
        results = bundle/'acceptance-demo'
        raw = wire(self.report)
        put(f'{run}/output.log', raw)
        controller = f'Trial evidence: {run}\n'.encode() + raw
        self.controller = put(results/self.mode/'controller.log', controller)
        put(bundle/'installed124.log', b'SWPlateAssistant.dll: OK\ntemplates.json: OK\n'
            + f'Installed results: {results.as_posix()}\n'.encode() + controller)
        self.status = put(bundle/'installed124.status', b'1')
        put(bundle/'commit', self.row['productCommit'].encode())
        put('reports/compound105/commit124', self.row['controllerCommit'].encode())
        package = self.root/bundle/'SWPlateAssistant-candidate.zip'
        with ZipFile(package, 'w') as archive:
            for name, data in [('SWPlateAssistant.dll', b'dll'), ('templates.json', b'{}')]:
                archive.writestr(name, data)
                put(bundle/name, data)
        self.current = put(bundle/'upgrade/current.zip', package.read_bytes())
        self.hashes['package'] = digest(package.read_bytes())
        put(bundle/'upgrade.sha256', f"{self.hashes['package']}  current.zip\n".encode())
        self.doc = dict(solidworks='2021 SP5.1', revision='29.5.1', bench='BM-02', records=[self.row])
        self.evidence = put('docs/Bm02Evidence.json', wire(self.doc))
        self.argv = ['audit_compound_exit.py', '124', self.row['runId'], self.hashes['receipt'],
                     self.row['bm02Blockers'], self.row.get('bm02RejectedSite', 'absent'),
                     self.row.get('bm02Rejection', 'absent')]
        self.enterContext(patch.object(sys, 'argv', self.argv))

    def test_audit_requires_independent_arguments_and_prints_only_bound_facts(self):
        self.stage()
        pin = self.validate(self.report)
        facts = ':'.join([self.row['fixtureId'], self.hashes['probe'].upper(),
                          self.hashes['plugin'].upper(), 'H53', 'T01', 'pair-check-38'])
        expected = (f"-StepRun '{self.row['runId']}' -PinnedBM02Hash '{self.hashes['demo.SLDPRT']}' "
                    f"-PinnedCompoundReceipt '{pin['guestReceipt']}' -PinnedCompoundFacts '{facts}'")
        self.assertEqual(audit.audit(), expected)
        for i, bad in enumerate(['125', '1'*32, '0'*64, 'B18', 'T02', 'pair-check-37'], start=1):
            argv = self.argv.copy()
            argv[i] = bad
            with self.subTest(i=i), patch.object(sys, 'argv', argv), self.assertRaisesRegex(
                    ValueError, 'independently reviewed'):
                audit.audit()

    def test_audit_rejects_package_drift_and_any_delivery(self):
        self.stage()
        audit.audit()
        for path, reason in [(self.current, 'package mismatch'),
                             (self.status.parent/'SWPlateAssistant.dll', 'candidate file mismatch'),
                             (self.status, 'unexpected controller status'),
                             (self.controller, 'unexpected delivery')]:
            old = path.read_bytes()
            path.write_bytes(b'0')
            with self.subTest(path=path.name), self.assertRaisesRegex(ValueError, reason):
                audit.audit()
            path.write_bytes(old)
        self.controller.with_name('demo.pdf').write_bytes(b'unexpected')
        with self.assertRaisesRegex(ValueError, 'unexpected delivery'):
            audit.audit()

    def test_audit_will_not_fall_back_to_an_older_failure(self):
        self.stage()
        newer = dict(self.row, round=125, runId='1'*32, fixtureId='2'*32, result='passed')
        for record, reason in [(newer, 'latest row'), (dict(newer, round=124), 'round sequence'),
                               (dict(newer, fixtureId=self.row['runId']), 'reused ID')]:
            self.evidence.write_bytes(wire(dict(self.doc, records=[self.row, record])))
            with self.subTest(reason=reason), self.assertRaisesRegex(ValueError, reason):
                audit.audit()


if __name__ == '__main__':
    unittest.main()
