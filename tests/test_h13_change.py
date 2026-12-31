from hashlib import sha256
import json
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch

import check_h13_change as change
from check_engineer import verify_product


class ChangeTests(unittest.TestCase):
    def setUp(self):
        self.product='A'*64
        identity=dict(source='factory',config='C'*64,format='D'*64,drawing='E'*64)
        original=dict(fixtureId='1'*32,partHash=sha256(b'original').hexdigest(),
                      h13DrawingSha256=sha256(b'drawing').hexdigest(),h13PdfSha256=sha256(b'pdf').hexdigest())
        self.source=dict(mode='engh13drawing',runId='2'*32,engineerHash=self.product,
                         revision='29.5.1',templateHash='C'*64,h13Template=identity,trial=original,
                         finishedAt='2026-12-31T11:00:00+08:00')
        trial=dict(original,h13Origin=original['fixtureId'],fixtureId='3'*32,entryPoint='SLDDRW',
                   h13Before='5/5',h13After='6/5',h13Callouts='6/5',h13Stale='review-H20',h13ReviewReturned='idle',h13ReviewPolls='1',
                   h13Source='unchanged',h13Dimensions='23/1/0',stage='passed',commandIds='51,52,53',
                   h13ChangedSha256=sha256(b'changed').hexdigest())
        trial.update({'h13Template_'+k:v for k,v in identity.items()})
        self.result=dict(self.source,mode=change.MODE,runId='4'*32,trial=trial,status='passed',phase='done',
                         probeHash='B'*64,installModule=True,moduleBeforeLoad=False,preloaded=False,
                         loaded=True,unloaded=True,exitRequested=True,closed=True,exitOk=True,probeCleanup=True,
                         beforeUnload=0,beforeClose=0,remaining=0,exitCode=0,loadCode=0,unloadCode=0,
                         errorReport=False,eventCheck='clear',monitorCorePercent=2,monitorsBefore=0,
                         remainingPids=[],monitorPids=[],observationSeconds=10,commandIds='51,52,53',
                         h13FilesVerified=True,closeMethod='WM_CLOSE',inputPolicy='dedicated-win10')
        for i,key in enumerate(('startedAt','trialEnded','unloadedAt','detachedAt',
                                'closeRequestedAt','observedAt','finishedAt')):
            self.result[key]=f'2026-12-31T12:0{i}:00+08:00'

    def test_pin_format_and_source(self):
        data=change.pin_bytes(self.source)
        self.assertEqual(data,b'\n'.join([b'1'*32,*(sha256(b).hexdigest().encode('ascii')
                      for b in (b'original',b'drawing',b'pdf')),b'a'*64,b'']))
        with patch('check_h13_change.host_alias',return_value='win10'),patch('check_h13_change.load_delivery') as load:
            with self.assertRaises(ValueError):
                change.source(Path('h13part'))
            load.assert_not_called()
            for mode in ('engh13drawing','engh13part'):
                load.return_value=(self.source,'archive','pdf')
                change.source(Path(mode))
                load.assert_called_with(Path(mode),mode)

    def test_installed_change_session(self):
        def check(data):
            verify_product(data,change.MODE,self.product)
        check(self.result)
        for key,value in dict(h13Source='changed',entryPoint='SLDPRT',fixtureId='1'*32,
                              h13Before='6/5',h13After='6/6',h13Callouts='5/5',h13Stale='blocked',h13ReviewReturned='busy',
                              h13ReviewPolls='401',h13Retained='unconfirmed-review-state',
                              h13Dimensions='22/1/0',h13Template_format='F'*64,h13Origin='../unsafe',
                              h13ChangedSha256=self.source['trial']['partHash'],h13Delivery='new',
                              draftPair='saved',h13PilotSha256='b'*64).items():
            with self.subTest(key=key),self.assertRaises(ValueError):
                check(dict(self.result,trial={**self.result['trial'],key:value}))
        for key,value in dict(remainingPids=[93],probeCleanup=False,unloadCode=1,moduleBeforeLoad=True,
                              inputChanged=False,inputPolicy='other',beforeRegister=0,mode='engh13part',
                              detachedAt=self.result['finishedAt'],h13FilesVerified=False,
                              engineerHash='F'*64,templateHash='F'*64).items():
            with self.subTest(key=key),self.assertRaises(ValueError):
                check(dict(self.result,**{key:value}))

    def test_file_and_run_identity(self):
        with TemporaryDirectory() as temp,patch('check_h13_change.source',return_value=self.source),\
                patch('check_h13_change.ROOT',Path(temp)),patch('builtins.print'):
            folder=Path(temp)/'engh13drawing'
            folder.mkdir()
            result=Path(temp)/'result'
            result.mkdir()
            log=Path('reports/runs')/(change.MODE+'-'+self.result['runId'])
            (Path(temp)/log).mkdir(parents=True)
            raw=json.dumps(self.result).encode()
            files={folder/'H13.change':change.pin_bytes(self.source),result/'demo.SLDPRT':b'changed',
                   result/'demo-复核.SLDDRW':b'drawing',result/'result.json':raw,Path(temp)/log/'output.log':raw,
                   result/'controller.log':('Trial evidence: '+str(log)+'\n').encode()}
            for path,content in files.items():
                path.write_bytes(content)
            change.verify(folder,result)
            for path,content in files.items():
                path.write_bytes(content+content if path.name=='controller.log' else content+b' ')
                with self.subTest(path=path),self.assertRaises(ValueError):
                    change.verify(folder,result)
                path.write_bytes(content)
            for key,value in dict(partHash='f'*64,h13Origin='9'*32,h13PdfSha256='8'*64,
                                  h13DrawingSha256='d'*64).items():
                updated=dict(self.result,trial={**self.result['trial'],key:value})
                for path in (result/'result.json',Path(temp)/log/'output.log'):
                    path.write_text(json.dumps(updated))
                with self.subTest(key=key),self.assertRaises(ValueError):
                    change.verify(folder,result)
