"""The original flat-bottom plate run cannot certify axial-profile extraction."""
import json
from pathlib import Path
import unittest

from check_views import verify


class AxialEvidence(unittest.TestCase):
    def test_native_profiles(self):
        path = Path(__file__).resolve().parents[1] / 'reports' / 'bores.log'
        data = json.loads(path.read_text(encoding='utf-8-sig'))
        verify(data, 'bores')
        for field, wrong in [('axialStep','12/8/4@1/3/8'), ('axialCone','8/4@82'),
                             ('axialGuard','H25x1')]:
            for value in (None, wrong):
                trial = dict(data['trial'])
                if value is None:
                    del trial[field]
                else:
                    trial[field] = value
                with self.subTest(field=field, value=value), self.assertRaises(ValueError):
                    verify({**data, 'trial':trial}, 'bores')
