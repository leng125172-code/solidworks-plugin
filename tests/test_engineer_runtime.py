import unittest
from check_engineer import verify_product


class InstalledCommandChecks(unittest.TestCase):
    def setUp(self):
        self.session=dict(mode='engmenu',status='passed',phase='done',revision='29.5.1',
                          engineerHash='A'*64,probeHash='B'*64,installModule=True,preloaded=False,loaded=True,unloaded=True,
                          exitRequested=True,closed=True,exitOk=True,probeCleanup=True,
                          beforeUnload=0,beforeClose=0,remaining=0,exitCode=0,loadCode=0,unloadCode=0,
                          errorReport=False,eventCheck='clear',monitorCorePercent=2,monitorsBefore=0,
                          remainingPids=[],monitorPids=[],observationSeconds=10,commandIds='51,52,53',
                          trial=dict(stage='passed',commandIds='51,52,53',settings='opened-cancelled'))

    def test_selected_parts_use_component_identity_and_checked_format(self):
        trial=dict(self.session['trial'],entryPoint='SLDASM',fixtureId='1'*32,assemblySelected='1/2',
                   assemblyProfile='archived',assemblyProfileSha256='d'*64,
                   assemblyUnique='1',assemblyCancel='clean',assemblySource='unchanged',assemblyExport='PDF',
                   assemblyProperties='verified',assemblyReturn='active',assemblyLeaf='demo-Plate-复核',
                   partHash='a'*64,assemblyHash='b'*64,assemblyPdfSha256='c'*64,
                   h07WorkViews='3',h07WorkSections='0')
        data=dict(self.session,mode='engassembly',trial=trial,inputPolicy='dedicated-win10',
                  moduleBeforeLoad=False,closeMethod='WM_CLOSE')
        def check(row):
            verify_product(row,'engassembly',self.session['engineerHash'])
        check(data)
        for key,value in dict(assemblySelected='2',assemblyUnique='2',assemblyProperties='missing',
                              assemblySource='changed',assemblyHash=trial['partHash'],entryPoint='SLDPRT',
                              assemblyExport='SLDDRW+PDF',assemblyReturn='part',assemblyCancel='saved',
                              assemblyProfile='unknown',assemblyProfileSha256='bad',
                              assemblyLeaf='../demo',h07WorkSections='1',h07WorkViews='1').items():
            with self.subTest(key=key),self.assertRaises(ValueError):
                check(dict(data,trial={**trial,key:value}))

    def test_assembly_title_requires_one_real_value_in_each_cell(self):
        from check_assembly import verify_assembly_title
        number=('DEMO-001',(378,271,398,275))
        name=('自建样板',(379,256,392,261))
        verify_assembly_title([name,number])
        for words in ([name], [number], [name,number,number],
                      [name,number,('“图样代号”',number[1])],
                      [name,('DEMO-001',name[1])], [name,('DEMO-001',(352,271,383,275))],
                      [number,('自建样板',number[1])], [name,('DEMO-002',number[1])]):
            with self.subTest(words=words),self.assertRaises(ValueError):
                verify_assembly_title(words)

    def h13_session(self,mode='engh13part'):
        trial=dict(self.session['trial'],fixtureId='b'*32,entryPoint='SLDPRT',h13Views='3',h13Bound='12',
                   h13SheetMm='420x297',h13HiddenViews='visible/visible/visible',h13Dimensions='23/1/0',
                   h13ThreadFirst='H10/H11',h13ReopenedThreadFirst='H10/H11',
                   h13X='0,15,45,75,105,120',h13Y='0,15,45,75,90',h13ReviewButton='available',
                   draftPair='saved',h13Delivery='SLDDRW+PDF',h13Reopened='3',h13Source='unchanged',
                   h13Segments='H01,1,T,0/H02,1,B,8/H03,2,B,5.596558/H04,2,T,0/H05,2,T,0/H06,2,T,0/'
                               'H07,3,T,0/H08,1,T,0/H09,1,T,0/H10,1,T,0/H11,2,B,1.446342/H12,4,B,3.596558',
                   h13ViewBoxesMm='110,130,230,220/341,130,361,220/331.2,71.87,370.8,124.13',
                   h13CalloutRims='15,75,8/45,75,10/75,75,8/105,75,13/15,45,13/45,45,14/'
                                  '75,45,15/105,45,10/15,15,8/45,15,8.5/75,15,8.5/105,15,14',
                   h13PdfSha256='a'*64,h13DrawingSha256='b'*64,partHash='c'*64)
        identity=dict(source='factory',config='C'*64,drawing='D'*64,format='E'*64)
        trial.update({'h13Template_'+k:v for k,v in identity.items()})
        if mode=='engh13drawing':
            trial.update(entryPoint='SLDDRW',h13Input='unchanged',h13Initial='6/0/0',h13Repeat='unchanged',
                         h13KeptX='0,15,45,75,105,120',h13InputSha256='d'*64)
        return dict(self.session,h13Template=identity,mode=mode,trial=trial,templateHash='C'*64,h13FilesVerified=True,
                    closeMethod='WM_CLOSE',detachedAt='2026-12-31T00:00:00+08:00')

    def test_h13_requires_real_reviewed_pair(self):
        row=self.h13_session()
        trial,identity=row['trial'],row['h13Template']
        def verify(data):
            verify_product(data,'engh13part','A'*64)
        verify(row)
        configured=dict(identity,source='configured',config='F'*64)
        verify(dict(row,h13Template=configured,trial=dict(trial,h13Template_source='configured',h13Template_config='F'*64)))
        for selection in (None,configured,dict(identity,source='configured'),dict(identity,format='D'*64)):
            with self.assertRaises(ValueError):
                verify(dict(row,h13Template=selection))
        for key,value in dict(h13Views='7',h13Bound='11',h13SheetMm='210x297',h13ViewBoxesMm='',
                h13Segments=trial['h13Segments'].replace('1.446342','4'),
                h13ThreadFirst='H10',h13ReopenedThreadFirst='H11',
                h13Dimensions='24/1/0',h13CalloutRims=trial['h13CalloutRims']+'/15,45,7',
                h13X='0,120',h13Y='0,90',h13HiddenViews='removed',h13Discard='clean',
                h13Blockers='H31/H47',h13ReviewButton='blocked',h13PreviewSha256='e'*64,
                h13PilotSha256='a'*64,h13Delivery='PDF',h13Reopened='0',draftPair='discarded',
                h13PdfSha256='b'*64,fixtureId='../wrong',h13Source='changed').items():
            with self.subTest(key=key),self.assertRaises(ValueError):
                verify(dict(row,trial={**trial,key:value}))
        for key,value in dict(mode='h13part',beforeRegister=0,h13FilesVerified=False,templateHash='').items():
            with self.subTest(key=key),self.assertRaises(ValueError):
                verify(dict(row,**{key:value}))

    def test_h13_existing_input_and_mode(self):
        mode='engh13drawing'
        row=self.h13_session(mode)
        trial=row['trial']
        verify_product(row,mode,'A'*64)
        for key,bad in dict(entryPoint='SLDPRT',h13Input='changed',h13Initial='0/0/0',
                            h13KeptX='0,15,45,75,105',h13InputSha256=trial['h13DrawingSha256'],h13Repeat='changed',
                            h13ThreadFirst='H11',h13ReopenedThreadFirst='H10',h13Source='changed',
                            h13ReviewButton='blocked',h13Dimensions='29/1/0').items():
            for value in (None,bad):
                with self.subTest(key=key,value=value),self.assertRaises(ValueError):
                    verify_product(dict(row,trial={**trial,key:value}),mode,'A'*64)
        for bad in ('d'*63,'x'*64,trial['partHash'],trial['h13PdfSha256']):
            with self.subTest(hash=bad),self.assertRaises(ValueError):
                verify_product(dict(row,trial=dict(trial,h13InputSha256=bad)),mode,'A'*64)
        part=self.h13_session()
        for report,request in ((row,'engh13part'),(part,mode),(dict(part,mode=mode),mode),
                               (dict(part,trial=dict(trial,entryPoint='SLDPRT')),'engh13part')):
            with self.assertRaises(ValueError):
                verify_product(report,request,'A'*64)

    def test_h13_collect_checks_original_drawing_bytes(self):
        from hashlib import sha256
        import json
        import os
        from pathlib import Path
        from tempfile import TemporaryDirectory
        from unittest.mock import patch
        import check_installed_h13 as h13

        mode='engh13drawing'
        stem='demo-复核/demo-复核'
        row=self.h13_session(mode)
        trial=row['trial']
        fixture=trial['fixtureId']
        names={'demo.SLDPRT':'partHash','demo.SLDDRW':'h13InputSha256',
               stem+'.SLDDRW':'h13DrawingSha256',stem+'.pdf':'h13PdfSha256'}
        files={name:name.encode() for name in names}
        for name,key in names.items():
            trial[key]=sha256(files[name]).hexdigest()
        row.update(runId='1'*32,engineerHash=sha256(b'dll').hexdigest().upper(),
                   templateHash=sha256(b'seed').hexdigest().upper())
        trial['h13Template_config']=row['h13Template']['config']=row['templateHash']
        raw=json.dumps(row).encode()
        with TemporaryDirectory() as tmp:
            root=Path(tmp)
            stage=root/'stage'
            out=stage/'acceptance'/mode
            out.mkdir(parents=True)
            (stage/'SWPlateAssistant.dll').write_bytes(b'dll')
            (stage/'templates.json').write_bytes(b'seed')
            folder=Path('reports/runs')/(mode+'-'+row['runId'])
            (root/folder).mkdir(parents=True)
            (root/folder/'output.log').write_bytes(raw)
            (out/'result.json').write_bytes(raw)
            (out/'controller.log').write_text('Trial evidence: '+str(folder))
            def fetch(cmd,**kwargs):
                self.assertEqual(cmd[0],'scp')
                prefix=f'win10:AppData/Local/SWOffline/fixtures/{fixture}/'
                self.assertTrue(cmd[-2].startswith(prefix))
                cmd[-1].write_bytes(files[cmd[-2][len(prefix):]])
            page='Pages: 1\nPage size: 1190.55 x 841.89 pts (A3)\nPage rot: 0\n'
            with patch.object(h13,'__file__',str(root/'tests/check_installed_h13.py')), \
                 patch.dict(os.environ,SW_H13_PROFILE_SHA256=''), \
                 patch.object(h13.subprocess,'run',side_effect=fetch), \
                 patch.object(h13.subprocess,'check_output',return_value=page), \
                 patch.object(h13,'verify_pdf',return_value=12) as verify_pdf,patch('builtins.print'):
                with self.assertRaisesRegex(ValueError,'result directory'):
                    h13.collect(stage,out,'engh13part')
                files['demo.SLDDRW']=files[stem+'.SLDDRW']
                with self.assertRaisesRegex(ValueError,'h13InputSha256'):
                    h13.collect(stage,out,mode)
                self.assertFalse((out/fixture).exists())
                files['demo.SLDDRW']=b'demo.SLDDRW'
                with self.assertRaisesRegex(SystemExit,'Factory template'):
                    h13.collect(stage,out,mode)
                verify_pdf.assert_called_once_with(out/fixture/(stem+'.pdf'),trial,threads=True,callouts=True)
                for name,original in files.items():
                    self.assertEqual((out/fixture/name).read_bytes(),original)

    def test_h13_pdf_shape(self):
        from check_installed_h13 import check_page
        page='Pages: 1\nPage size: 1190.55 x 841.89 pts (A3)\nPage rot: 0\n'
        check_page(page)
        for old,new in [('Pages: 1','Pages: 2'),('1190.55','842'),('rot: 0','rot: 90')]:
            with self.assertRaises(ValueError):
                check_page(page.replace(old,new))

    def test_repeat_requires_both_runs(self):
        checks=dict(fixtureId='a'*32,manualShiftMm='-6',fullRepeat='19-preserved-cancelled',
                    repairInput='18-without-6x3',firstDelivery='unchanged',
                    draftDimensions='18',draftPair='saved',draftReopen='18',
                    draftSource='unchanged',notesRerun='unchanged',sheetCount='19',
                    positions='preserved',existingOutput='protected',sideThicknessMm='8',
                    isoReopened='1')
        trial=dict(self.session['trial'],**checks)
        row=dict(self.session,mode='engrepeat',trial=trial)
        verify_product(row,'engrepeat','A'*64)
        for key in checks:
            with self.subTest(key=key),self.assertRaises(ValueError):
                verify_product(dict(row,trial={**trial,key:'invalid'}),'engrepeat','A'*64)

    def test_identity_exit_and_callbacks(self):
        verify_product(self.session,'engmenu','A'*64)
        for name,value in [('probeHash','A'*64),('engineerHash','C'*64),('monitorPids',[123]),
                           ('monitorCorePercent',50),('loadCode',2),('unloadCode',1),('beforeUnload',1),
                           ('beforeClose',1),('errorReport',True),('exitCode',1),('eventCheck','fault'),
                           ('commandIds','51,52,54'),('timeout',True)]:
            with self.subTest(field=name),self.assertRaises(ValueError):
                verify_product({**self.session,name:value},'engmenu','A'*64)

    def test_relocated_bundle(self):
        checks=dict(slotRefs='3',savedRefs='3',bundleSources='3-unchanged',
                    slot_draftDimensions='14',slot_draftDiscard='clean',slot_draftSource='unchanged',
                    deliveryBlocked='D01-middle',missingReview='D01-no-target',
                    draftSource='unchanged',draftDimensions='18',draftDiscard='clean',
                    draftPair='saved',draftReopen='18',styleDimensions='19',sideThicknessMm='8',
                    isoReopened='1',positions='preserved',holeScales='2/2/0.8',
                    slotWarnings='0',partWarnings='0',savedWarnings='0',fixtureId='a'*32)
        row=dict(self.session,mode='engbundle',trial=dict(self.session['trial'],**checks),
                 runId='a'*32,bundleHash='ED6756D6C2411A2409F324389F8C04E56538A07FA944C9A1C2DB8700715873DE')
        verify_product(row,'engbundle','A'*64)
        for key in checks:
            with self.subTest(key=key),self.assertRaises(ValueError):
                verify_product(dict(row,trial={**row['trial'],key:'invalid'}),'engbundle','A'*64)
        for key in ('bundleHash','runId'):
            with self.subTest(key=key),self.assertRaises(ValueError):
                verify_product({**row,key:'invalid'},'engbundle','A'*64)

    def test_installed_template_guards(self):
        checks=dict(entryPoint='SLDPRT',beforeDatum='unchanged',missingDrawing='blocked',
                    missingFormat='blocked',sheetMismatch='blocked',missingProperty='blocked',
                    titleOverflow='blocked',templateRetry='default-cancelled',draftSource='unchanged',
                    fixtureId='a'*32)
        trial=dict(self.session['trial'],**checks)
        row=dict(self.session,mode='engtemplate',trial=trial,templateSourceOnly=True)
        verify_product(row,'engtemplate','A'*64)
        for key in checks:
            with self.subTest(key=key),self.assertRaises(ValueError):
                verify_product(dict(row,trial={**trial,key:'invalid'}),'engtemplate','A'*64)
        with self.assertRaises(ValueError):
            verify_product(dict(row,templateSourceOnly=False),'engtemplate','A'*64)

    def test_missing_dimension_blocks_delivery(self):
        checks=dict(entryPoint='SLDDRW',fixtureId='a'*32,beforeDatum='unchanged',
                    draftDimensions='14',deliveryBlocked='D01-middle',missingReview='D01-no-target',
                    draftSource='unchanged',draftDiscard='clean')
        trial=dict(self.session['trial'],**checks)
        row=dict(self.session,mode='engmissingdim',trial=trial,reviewSourceOnly=True)
        verify_product(row,row['mode'],'A'*64)
        for key in checks:
            with self.subTest(key=key),self.assertRaises(ValueError):
                verify_product(dict(row,trial={**trial,key:'invalid'}),row['mode'],'A'*64)
        with self.assertRaises(ValueError):
            verify_product(dict(row,reviewSourceOnly=False),row['mode'],'A'*64)

    def test_installed_no_room(self):
        checks=dict(entryPoint='SLDDRW',beforeDatum='unchanged',spaceMm='6',spaceActive='source',spaceHint='S17',
                    deliveryBlocked='S17-parallel',draftSource='unchanged',retry='cancelled',fixtureId='a'*32)
        trial=dict(self.session['trial'],**checks)
        row=dict(self.session,mode='engspace',trial=trial,reviewSourceOnly=True)
        verify_product(row,'engspace','A'*64)
        other=dict(row,mode='engxspace',trial=dict(trial,deliveryBlocked='X-ordinate',spaceHint='X'))
        verify_product(other,'engxspace','A'*64)
        for case in (dict(row,trial=other['trial']),dict(other,trial=trial)):
            with self.assertRaises(ValueError):
                verify_product(case,case['mode'],'A'*64)
        for key in checks:
            with self.subTest(key=key),self.assertRaises(ValueError):
                verify_product(dict(row,trial={**trial,key:'invalid'}),'engspace','A'*64)
        with self.assertRaises(ValueError):
            verify_product(dict(row,reviewSourceOnly=False),'engspace','A'*64)

    def test_installed_preview_block(self):
        checks=dict(entryPoint='SLDDRW',beforeDatum='unchanged',draftDimensions='14',
                    deliveryBlocked='S16',located='middle-right',deliveryRestored='yes',
                    draftDiscard='clean',draftSource='unchanged',fixtureId='c'*32)
        trial=dict(self.session['trial'],**checks)
        row=dict(self.session,mode='engblock',trial=trial,reviewSourceOnly=True)
        verify_product(row,'engblock','A'*64)
        for field in checks:
            with self.subTest(field=field),self.assertRaises(ValueError):
                verify_product(dict(row,trial={**trial,field:'wrong'}),'engblock','A'*64)
        for change in [dict(reviewSourceOnly=False),dict(remainingPids=[1]),dict(mode='engclose')]:
            with self.subTest(change=change),self.assertRaises(ValueError):
                verify_product({**row,**change},'engblock','A'*64)

    def test_installed_collision_lookup(self):
        expected=dict(entryPoint='SLDDRW',collisions='5',dismiss='unchanged',selected='2',
                      pair='matched',distinctPairs='5',pairsMm='20-25,25-30,30-35,35-40,40-45',
                      readonly='yes',drawingBytes='unchanged',noExport='true',fixtureId='a'*32)
        trial=dict(self.session['trial'],**expected)
        row=dict(self.session,mode='engreview',trial=trial,reviewSourceOnly=True)
        with self.assertRaises(ValueError):
            verify_product(dict(row,reviewSourceOnly=False),'engreview','A'*64)
        verify_product(row,'engreview','A'*64)
        for field in expected:
            with self.subTest(field=field),self.assertRaises(ValueError):
                verify_product(dict(row,trial={**trial,field:'wrong'}),'engreview','A'*64)
        for values in ('20-25,25-30,30-35,35-40,35-40','20-30,25-30,30-35,35-40,40-45'):
            with self.assertRaises(ValueError):
                verify_product(dict(row,trial=dict(trial,pairsMm=values)),'engreview','A'*64)

    def test_menu_after_host_exit(self):
        row=dict(self.session,preloaded=True,loadCode=2)
        verify_product(row,'engmenu','A'*64)
        for update in [dict(installModule=False),dict(unloaded=False),dict(loadCode=0),
                       dict(mode='engclose',trial=dict(row['trial'],entryPoint='SLDDRW'))]:
            item={**row,**update}
            with self.subTest(update=update),self.assertRaises(ValueError):
                verify_product(item,item['mode'],'A'*64)

    def test_invalid_menu(self):
        for ids in ('1,2,2','0,1,2','1,2,65536','1,2,3,4','-1,2,3','1,2,01'):
            with self.subTest(ids=ids),self.assertRaises(ValueError):
                verify_product({**self.session,'commandIds':ids,
                                'trial':{**self.session['trial'],'commandIds':ids}},'engmenu','A'*64)

    def test_entry_points(self):
        for mode,field,value in [('engmenu','settings','opened-cancelled'),
                                 ('engholes','reviewMenu','opened-closed'),('engslots','entryPoint','SLDPRT'),
                                 ('engpanel','entryPoint','SLDDRW'),('engpartpanel','entryPoint','SLDPRT'),
                                 ('engclose','entryPoint','SLDDRW')]:
            data={**self.session,'mode':mode,'trial':{**self.session['trial'],field:value}}
            if mode=='engholes':
                guards=dict(sideGuard='V17',sideSource='unchanged',sideDelivery='no-copy-or-export',
                            coordinateViews='16+1+0',coordinateGuard='H21',
                            coordinateDiscard='original-active-no-export')
                data['trial'].update(guards)
                with self.assertRaises(ValueError):
                    verify_product(data,mode,'A'*64)
                data['trial']['countReview']='H10 7 readonly'
                with self.assertRaises(ValueError):
                    verify_product(data,mode,'A'*64)
                data['trial']['missingReviewAll']='H42 7 readonly'
                for key in guards:
                    incomplete=data['trial'].copy()
                    del incomplete[key]
                    with self.subTest(missing=key),self.assertRaisesRegex(ValueError,key):
                        verify_product({**data,'trial':incomplete},mode,'A'*64)
            verify_product(data,mode,'A'*64)
            data['trial'][field]='wrong'
            with self.subTest(mode=mode),self.assertRaises(ValueError):
                verify_product(data,mode,'A'*64)

    def test_installed_restart_chain(self):
        from check_engineer import verify_restart
        from datetime import datetime, timezone, timedelta
        def record(mode,offset):
            t=datetime(2026,1,1,tzinfo=timezone.utc)+timedelta(minutes=offset)
            timeline={k:(t+timedelta(seconds=i)).isoformat() for i,k in enumerate(
                ('startedAt','trialEnded','detachedAt','closeRequestedAt','observedAt','finishedAt'))}
            session=dict(self.session,mode=mode,installModule=True,preloaded=bool(offset),loadCode=2 if offset else 0,unloaded=False,hostUnload=True,commandsAtClose='51,52,53',
                         profileHash='D'*64,trial=dict(self.session['trial'],savedDefault='GB-A4',
                         settings='saved' if not offset else 'reopened'),**timeline)
            session.pop('unloadCode')
            return session
        a=dict(record('engsave',0),runId='a'*32)
        b=dict(record('engload',1),runId='b'*32,saveRun=a['runId'])
        verify_restart(a,b,'A'*64)
        for k,v in [('preloaded',False),('loadCode',0),('installModule',False),('profileHash','E'*64),('probeHash','F'*64),('saveRun','d'*32),('runId',a['runId']),
                    ('unloadCode',0),('unloaded',True),('hostUnload',False),('commandsAtClose','1,2,3'),
                    ('closeRequestedAt',a['startedAt']),('startedAt',a['startedAt'])]:
            with self.subTest(k=k),self.assertRaises(ValueError):
                verify_restart(a,dict(b,**{k:v}),'A'*64)
