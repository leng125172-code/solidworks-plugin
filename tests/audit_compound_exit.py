"""Read-only TC-TAP-04 pin proposal. Run after recording a failed round, before
replacing its installed candidate. Prints proposed PowerShell parameters only. No guest access or writes.
The actual guest files and registry are still checked by UpgradeTrial.ps1.
"""
from datetime import datetime
from hashlib import sha256
import json
from pathlib import Path
import re
import sys
from zipfile import ZipFile

ROOT = Path(__file__).resolve().parents[1]
MODE = 'engbm02compoundpart'
TEMPLATE = 'd9a98e78c5c3eb0a2b9e158db307437973f5270391da3b5808b99a1332234572'
COMMAND = '41771,41770,41772'
TIMES = 'startedAt trialEnded unloadedAt detachedAt closeRequestedAt observedAt finishedAt'.split()
OBS = 'Reference Display Anchor Rim View Zone Paper Outline Rows Text Dimension Leader Cross Move Extent Line'.split()
FACTS = dict(stage='bm02CommandError', entryPoint='SLDPRT', bm02Bound='tap-compound-2',
             bm02DatumPrompt='verified', bm02Source='unchanged')
DIGEST_KEYS = {'receipt','package','plugin','template','probe','demo.SLDPRT'}

def require(ok, reason):
    if not ok:
        raise ValueError(reason)

def parse(raw):
    def unique(pairs):
        obj = dict(pairs)
        require(len(obj) == len(pairs), 'duplicate JSON field')
        return obj
    return json.loads(raw, object_pairs_hook=unique)

def digest(raw):
    return sha256(raw).hexdigest()

def exact(obj, expected, extra=()):
    require(type(obj) is dict and set(obj) == set(expected).union(extra), 'record schema mismatch')
    for k, v in expected.items():
        require(type(obj[k]) is type(v) and obj[k] == v, 'unexpected ' + k)

def stamp(value):
    require(re.fullmatch(r'\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d\.\d{7}\+08:00', value), 'timestamp format')
    return datetime.fromisoformat(value)

def monitor(r):
    stamps = [stamp(r[k]) for k in TIMES]
    require(stamps == sorted(stamps) and (stamps[-1]-stamps[-2]).total_seconds() >= 10, 'exit timing')
    samples = r['monitorSamples']
    require(type(samples) is list and len(samples) >= 3, 'missing monitor samples')
    pid, start = samples[0]['pid'], samples[0]['started']
    require(type(pid) is int and pid > 0 and type(r['process']) is int and
            r['process'] > 0 and pid != r['process'], 'PID mismatch')
    last = stamp(start)
    require(last >= stamps[0], 'pre-existing monitor')
    cpu = 0
    for s in samples:
        exact(s, dict(pid=pid, started=start), ['at','cpu'])
        current = stamp(s['at'])
        require(last < current <= stamps[1] and type(s['cpu']) in (int,float) and s['cpu'] >= cpu,
                'invalid CPU sample')
        last, cpu = current, s['cpu']
    elapsed = (last-stamp(samples[0]['at'])).total_seconds()
    percent = r['monitorCorePercent']
    require(elapsed >= 9 and type(percent) in (int,float) and 0 <= percent < 50 and
            abs(percent-100*(cpu-samples[0]['cpu'])/elapsed) <= .000501, 'invalid monitor CPU')

def check_layout(detail):
    # Only diagnostics emitted by CapturePlateIssue for a B18 layout failure.
    count = r'(?:'+'|'.join(OBS)+r')-[1-9][0-9]?'
    parts = re.fullmatch('('+count+'(?:/'+count+r')*)/neighbor-[0-9]{1,2}/below-[0-9]{1,2}/aim-[01]'
                         r'(?:/tip-[0-4]/[0-9](?:/[0-9])?/[0-9]{1,2}/-?[0-9]{1,6}(?:,-?[0-9]{1,6}){0,3}'
                         r'/-?[0-9]{1,6}(?:,-?[0-9]{1,6})?/-?[0-9]{1,6})?'
                         r'(?:/refresh-[0-2](?:/-?[0-9]{1,6}(?:,-?[0-9]{1,6})?){2})?', detail)
    require(parts, 'unrecognized B18 detail')
    order = [OBS.index(x.split('-')[0]) for x in parts[1].split('/')]
    require(order == sorted(set(order)), 'unexpected blocker order')

def validate(row, raw):
    hashes = row['sha256']
    require(set(hashes) == DIGEST_KEYS and all(re.fullmatch('[0-9a-f]{64}', v) for v in hashes.values()),
            'unexpected digests or delivery hashes')
    require(digest(raw) == hashes['receipt'] and hashes['template'] == TEMPLATE and
            hashes['probe'] != hashes['plugin'], 'receipt or candidate hash mismatch')
    require(row['round'] >= 124, 'historical run must use its embedded pin')
    blocker = row['bm02Blockers']
    require(blocker in ('B14','B18','H53'), 'unknown compound blocker')
    facts = dict(FACTS, bm02Blockers=blocker, fixtureId=row['fixtureId'])
    if blocker == 'B14':
        # A match failure identifies no site. Both exact schemas below must
        # reject even null, empty or literal "absent" diagnostic properties.
        result = 'failed-compound-match'
    else:
        site, detail = row.get('bm02RejectedSite'), row.get('bm02Rejection')
        require(site in ('T01','T02') and type(detail) is str, 'unknown site or missing detail')
        facts.update(bm02RejectedSite=site, bm02Rejection=detail)
        if blocker == 'H53':
            require(re.fullmatch(r'pair-check-(?:[1-9]|[1-4][0-9]|5[0-4]|40/rows--?[0-9]{1,6}(?:,-?[0-9]{1,6}){8})', detail), 'unknown H53 pair check')
            result = row['result']
            require(result in ('failed-compound-selection', 'failed-compound-attachment'), 'unexpected H53 result')
        else:
            check_layout(detail)
            result = 'failed-compound-layout'
    exact(row, dict(facts, result=result, mode=MODE),
          ['runId','sha256','round','productCommit','controllerCommit'])
    r = parse(raw)
    fields = dict(runId=row['runId'], status='failed', phase='done', mode=MODE, failedAt=MODE,
                  session=1, inputPolicy='dedicated-win10', revision='29.5.1', commandIds=COMMAND,
                  templateHash=TEMPLATE.upper(), engineerHash=hashes['plugin'].upper(),
                  probeHash=hashes['probe'].upper(), eventCheck='clear', closeMethod='WM_CLOSE',
                  line=329 if row["round"] >= 133 else 327, hresult=-2146233087, monitorDuringClose=None, remainingPids=[],
                  monitorPids=[], observationSeconds=10)
    fields.update(dict.fromkeys('frameReady loaded unloaded installModule closed exitOk exitRequested probeCleanup'.split(), True))
    fields.update(dict.fromkeys('errorReport preloaded moduleBeforeLoad'.split(), False))
    fields.update(dict.fromkeys('monitorsBefore beforeClose beforeUnload loadCode unloadCode exitCode remaining'.split(), 0))
    exact(r, fields, TIMES+['process','monitorSamples','monitorCorePercent','trial'])
    exact(r['trial'], dict(facts, commandIds=COMMAND, partHash=hashes['demo.SLDPRT'],
                           error='InvalidOperationException', hr='-2146233079'))
    monitor(r)
    del r['probeCleanup']
    guest = digest(json.dumps(r, separators=(',',':'), allow_nan=False).encode('ascii')).upper()
    # Independently compact the original host wire bytes, leaving JSON tokens
    # untouched. Restrict this to the known ASCII-only receipt schema.
    wire = re.sub(rb'"(?:\\.|[^"\\])*"|\s+', lambda m: m[0] if m[0].startswith(b'"') else b'', raw)
    suffix = b',"probeCleanup":true}'
    require(wire.endswith(suffix) and digest(wire[:-len(suffix)]+b'}').upper() == guest,
            'guest digests disagree')
    pin = dict(guestReceipt=guest, probeHash=r['probeHash'], engineerHash=r['engineerHash'],
               fixtureId=row['fixtureId'], partHash=hashes['demo.SLDPRT'], bm02Blockers=blocker)
    if blocker != 'B14':
        pin.update(bm02RejectedSite=site, bm02Rejection=detail)
    return pin

def audit():
    doc = parse((ROOT/'docs/Bm02Evidence.json').read_bytes())
    require((doc['solidworks'], doc['revision'], doc['bench']) == ('2021 SP5.1','29.5.1','BM-02'), 'wrong bench')
    rows = doc['records']
    numbers = [x['round'] for x in rows]
    require(all(type(n) is int and n > 0 for n in numbers) and numbers == sorted(set(numbers)), 'invalid round sequence')
    ids = [x[k] for x in rows for k in ('runId','fixtureId')]
    require(len(ids) == len(set(ids)) and all(re.fullmatch('[a-f0-9]{32}', s) for s in ids), 'invalid or reused ID')
    row = rows[-1]
    n, run = row['round'], row['runId']
    require(row['result'] in ('failed-compound-match','failed-compound-layout','failed-compound-selection','failed-compound-attachment') and row['mode'] == MODE,
            'latest row is not a recognized compound failure')
    relative = f'reports/runs/{MODE}-{run}'
    log = ROOT/relative/'output.log'
    require(set(log.parent.iterdir()) == {log} and not log.is_symlink(), 'unexpected trial files')
    raw = log.read_bytes()
    pin = validate(row, raw)
    matches = [p for p in (ROOT/'reports').glob(f'engineer-*/installed{n}.log') if raw in p.read_bytes()]
    require(len(matches) == 1, 'no unique installation log')
    path = matches[0]
    bundle = path.parent
    require(path.with_suffix('.status').read_text().strip() == '1', 'unexpected controller status')
    head = path.read_bytes().splitlines()[:4]
    require(head[:2] == [b'SWPlateAssistant.dll: OK', b'templates.json: OK'] and
            head[3] == f'Trial evidence: {relative}'.encode(), 'unexpected controller evidence')
    folder = head[2].decode().removeprefix('Installed results: ')
    require(re.fullmatch(r'reports/engineer-[a-zA-Z0-9]+/acceptance-[a-zA-Z0-9]+', folder)
            and (ROOT/folder).parent == bundle, 'invalid acceptance path')
    mode = ROOT/folder/MODE
    controller = mode/'controller.log'
    require(set(mode.parent.iterdir()) == {mode} and set(mode.iterdir()) == {controller} and
            raw in controller.read_bytes() and controller.read_bytes() in path.read_bytes(), 'unexpected delivery or controller files')
    for key, file in [('productCommit', bundle/'commit'), ('controllerCommit',ROOT/f'reports/compound105/commit{n}')]:
        require(re.fullmatch('[a-f0-9]{40}', row[key]) and file.read_text().strip() == row[key], 'commit mismatch')
    h = row['sha256']
    package = bundle/'SWPlateAssistant-candidate.zip'
    require(digest(package.read_bytes()) == h['package'] == digest((bundle/'upgrade/current.zip').read_bytes()) and
            (bundle/'upgrade.sha256').read_text().splitlines()[0].split() == [h['package'],'current.zip'], 'package mismatch')
    with ZipFile(package) as z:
        for name, key in [('SWPlateAssistant.dll','plugin'),('templates.json','template')]:
            require(z.namelist().count(name) == 1 and digest(z.read(name)) == h[key] ==
                    digest((bundle/name).read_bytes()), 'candidate file mismatch')
    # "absent" is an explicit caller acknowledgement, never a receipt value.
    location = ['absent','absent'] if pin['bm02Blockers'] == 'B14' else [pin['bm02RejectedSite'], pin['bm02Rejection']]
    require(sys.argv[1:] == [str(n), run, h['receipt'], pin['bm02Blockers'], *location],
            'pass the independently reviewed round, run ID, output.log SHA256, blocker, site and detail')
    facts = ':'.join([pin['fixtureId'], pin['probeHash'], pin['engineerHash'], pin['bm02Blockers'], *location])
    if n >= 133:
        facts += ':329'
    return (f"-StepRun '{run}' -PinnedBM02Hash '{pin['partHash']}' "
            f"-PinnedCompoundReceipt '{pin['guestReceipt']}' -PinnedCompoundFacts '{facts}'")

if __name__ == '__main__':
    try:
        print(audit())
    except Exception as e:
        sys.exit(f'REJECT {type(e).__name__}: {e}')
