import unittest
from check_engineer import verify_product


class InstalledCommandChecks(unittest.TestCase):
    def setUp(self):
        self.session=dict(mode='engmenu',status='passed',phase='done',revision='29.5.1',
                          engineerHash='A'*64,probeHash='B'*64,loaded=True,unloaded=True,
                          exitRequested=True,closed=True,exitOk=True,probeCleanup=True,
                          beforeUnload=0,beforeClose=0,remaining=0,exitCode=0,loadCode=0,unloadCode=0,
                          errorReport=False,eventCheck='clear',monitorCorePercent=2,monitorsBefore=0,
                          remainingPids=[],monitorPids=[],observationSeconds=10,commandIds='51,52,53',
                          trial=dict(stage='passed',commandIds='51,52,53',settings='opened-cancelled'))

    def test_identity_exit_and_callbacks(self):
        verify_product(self.session,'engmenu','A'*64)
        for name,value in [('probeHash','A'*64),('engineerHash','C'*64),('monitorPids',[123]),
                           ('monitorCorePercent',50),('loadCode',2),('unloadCode',1),('beforeUnload',1),
                           ('beforeClose',1),('errorReport',True),('exitCode',1),('eventCheck','fault'),
                           ('commandIds','51,52,54'),('timeout',True)]:
            with self.subTest(field=name),self.assertRaises(ValueError):
                verify_product({**self.session,name:value},'engmenu','A'*64)

    def test_invalid_menu(self):
        for ids in ('1,2,2','0,1,2','1,2,65536','1,2,3,4','-1,2,3','1,2,01'):
            with self.subTest(ids=ids),self.assertRaises(ValueError):
                verify_product({**self.session,'commandIds':ids,
                                'trial':{**self.session['trial'],'commandIds':ids}},'engmenu','A'*64)

    def test_entry_points(self):
        for mode,field,value in [('engmenu','settings','opened-cancelled'),
                                 ('engholes','reviewMenu','opened-closed'),('engslots','entryPoint','SLDPRT')]:
            data={**self.session,'mode':mode,'trial':{**self.session['trial'],field:value}}
            verify_product(data,mode,'A'*64)
            data['trial'][field]='wrong'
            with self.subTest(mode=mode),self.assertRaises(ValueError):
                verify_product(data,mode,'A'*64)
