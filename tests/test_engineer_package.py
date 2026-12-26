import hashlib
import importlib.util
from pathlib import Path
import tempfile
import unittest
from zipfile import ZipFile

ROOT=Path(__file__).resolve().parents[1]
spec=importlib.util.spec_from_file_location('local_setup',ROOT/'packaging/build.py')
builder=importlib.util.module_from_spec(spec)
spec.loader.exec_module(builder)


class EngineerPackage(unittest.TestCase):
    def setUp(self):
        temp=tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.stage=Path(temp.name)
        self.dll=self.stage/'SWPlateAssistant.dll'
        self.dll.write_bytes(b'unit-test-assembly')
        self.seed=self.stage/'templates.json'
        self.seed.write_bytes((ROOT/'offline/templates.json').read_bytes())
        self.sign_manifest()

    def sign_manifest(self):
        (self.stage/'SHA256SUMS').write_text(''.join(
            f'{hashlib.sha256(file.read_bytes()).hexdigest()}  {file.name}\n'
            for file in (self.dll,self.seed)))

    def test_whitelist_and_no_overwrite(self):
        for name in ('SWOfflineProbe.dll','SolidWorks.Interop.sldworks.dll','templates.local.json','demo.SLDDRW'):
            (self.stage/name).write_bytes(b'excluded')
        with ZipFile(builder.package(self.stage)) as archive:
            self.assertCountEqual(archive.namelist(),['Setup.ps1','SWPlateAssistant.dll','templates.json','README.md'])
            script=archive.read('Setup.ps1').decode('utf-8-sig')
            self.assertNotIn('_HASH@',script)
            for file in (self.dll,self.seed):
                self.assertIn(hashlib.sha256(file.read_bytes()).hexdigest().upper(),script)
        with self.assertRaises(FileExistsError):
            builder.package(self.stage)

    def test_changed_dll(self):
        self.dll.write_bytes(b'unexpected')
        with self.assertRaises(ValueError):
            builder.package(self.stage)

    def test_private_seed_even_with_matching_manifest(self):
        self.seed.write_text('{}')
        self.sign_manifest()
        with self.assertRaises(ValueError):
            builder.package(self.stage)
