"""Verify an installed export rejection and clean shutdown. Never certifies delivery."""
from hashlib import sha256
from zipfile import ZipFile
from pathlib import Path
import re
import sys

from audit_compound_exit import COMMAND, TEMPLATE, TIMES, exact, monitor, parse, require


def verify(raw, guest, run, package, files):
    def digest(p):
        require(p.is_file() and not p.is_symlink(),'regular file')
        return sha256(p.read_bytes()).hexdigest()

    report=parse(raw)
    snapshot=parse(guest)
    require(report.pop('probeCleanup',None) is True and report==snapshot,'terminal snapshot')
    mode='engbm02pdferrordrawing'
    dll=digest(package/'SWPlateAssistant.dll')
    require(TEMPLATE==digest(package/'templates.json'),'factory template')
    archive=package/'SWPlateAssistant-candidate.zip'
    require(digest(archive)==(package/'upgrade.sha256').read_text().split()[0],'archive pin')
    with ZipFile(archive) as z:
        for name,wanted in [('SWPlateAssistant.dll',dll),('templates.json',TEMPLATE)]:
            require(z.namelist().count(name)==1 and sha256(z.read(name)).hexdigest()==wanted,name)
    require(re.fullmatch('[A-F0-9]{64}',report['probeHash']) and report['probeHash']!=dll.upper(),
            'independent controller')
    fields=dict(runId=run,mode=mode,phase='done',status='failed',session=1,failedAt=mode,
                revision='29.5.1',inputPolicy='dedicated-win10',commandIds=COMMAND,
                templateHash=TEMPLATE.upper(),engineerHash=dll.upper(),probeHash=report['probeHash'],
                closeMethod='WM_CLOSE',eventCheck='clear',monitorPids=[],remainingPids=[],
                monitorDuringClose=None,observationSeconds=10,hresult=-2146233087)
    fields.update(dict.fromkeys('frameReady loaded unloaded installModule closed exitOk exitRequested'.split(),True))
    fields.update(dict.fromkeys('errorReport preloaded moduleBeforeLoad'.split(),False))
    fields.update(dict.fromkeys('monitorsBefore beforeClose beforeUnload loadCode unloadCode exitCode remaining'.split(),0))
    for row in (report,snapshot):
        exact(row,fields,TIMES+['line','process','monitorSamples','monitorCorePercent','trial'])
        require(type(row['line']) is int and row['line']>0,'error location')
        monitor(row)
    t=report['trial']
    require(re.fullmatch('[a-f0-9]{32}',run) and re.fullmatch('[a-f0-9]{32}',t['fixtureId']) and
            run!=t['fixtureId'],'fixture and commands')
    expected=dict(commandIds=report['commandIds'],stage='bm02CommandError',entryPoint='SLDDRW',
                  error='InvalidOperationException',hr='-2146233079',bm02Bound='tap-compound-2',
                  bm02Source='unchanged',bm02Input='unchanged',bm02Initial='4/0/0',
                  bm02Formats='default',bm02DatumPrompt='verified',bm02SavePrompt='verified',
                  bm02ReviewButton='available',bm02FailureFixture='exclusive-pdf-released',
                  bm02FailureClosed='3',bm02SheetMm='420x297',bm02TapDesign='M6x1-6H:14/M6x1-6H:10',
                  bm02Rim='35,30,7/90,30,10')
    expected.update({'bm02Work'+k:v for k,v in dict(Views='3',Sections='0',Face='front/front',
                    Remaining='0/0',Segments='2/2',Threads='2',Thickness='15',Widths='250',X='0,35,90',
                    XOverrides='0',XRefs='E/E+E/E+E',Y='0,30,150',YOverrides='0',YRefs='E/E+E/E+E',
                    Printed0='M6:C1X45',Printed1='M6:CB10Z5',Marks='M6:C1X45,M6:CB10Z5',
                    References='verified').items()})
    require(not files.is_symlink() and files.is_dir(),'fixture folder')
    names={p.name for p in files.iterdir()}
    work=[n for n in names if re.fullmatch(r'SWDraft-[a-f0-9]{32}\.SLDDRW',n)]
    require(len(work)==1 and names=={'demo.SLDPRT','demo.SLDDRW',*work},'retained work only')
    for k,n in [('partHash','demo.SLDPRT'),('bm02InputSha256','demo.SLDDRW'),('bm02FailureWorkSha256',work[0])]:
        require((files/n).stat().st_size>0,n)
        expected[k]=digest(files/n)
    require(expected['bm02InputSha256']!=expected['bm02FailureWorkSha256'],'work copy unchanged')
    exact(t,expected,['fixtureId','bm02SaveIssue'])
    require(re.fullmatch(r'PDF-export/-?[0-9]{1,10}/-?[0-9]{1,10}',t['bm02SaveIssue']),'export error')
    return t['bm02SaveIssue']


if __name__=='__main__':
    folder,guest,package,files=map(Path,sys.argv[1:])
    mode,run=folder.name.split('-')
    require(mode=='engbm02pdferrordrawing','negative test path')
    issue=verify((folder/'output.log').read_bytes(),guest.read_bytes(),run,package,files)
    print('Verified shutdown only. Delivery FAILED:',issue)
