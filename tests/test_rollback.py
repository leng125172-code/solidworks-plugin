import unittest
from run_rollback import check_receipt


class RollbackReceipt(unittest.TestCase):
    def test_both_installs_and_all_protection_checks_required(self):
        current,previous='A'*64,'B'*64
        lines=['PASS current Verify','PASS wrong version rejected','PASS current Uninstall']
        preserved='PASS profile and five files preserved'
        for version in ('previous','current'):
            lines.extend([f'PASS {version} Check',preserved,f'PASS {version} Install',
                          f'PASS {version} Verify',preserved])
            if version=='previous':
                lines.append('PASS previous Uninstall')
        lines.append(f'PASS restored {current} after {previous}')
        check_receipt(lines,current,previous)
        for i in range(len(lines)):
            with self.subTest(i=i),self.assertRaises(ValueError):
                check_receipt(lines[:i]+lines[i+1:],current,previous)
        for a,b in [(previous,current),(current,current)]:
            with self.assertRaises(ValueError):
                check_receipt(lines,a,b)
