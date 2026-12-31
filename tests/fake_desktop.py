"""Offline SSH stub for the dedicated Win10 dispatcher tests."""


def fake_desktop(root):
    fake=root/'ssh'
    fake.write_text("""#!/usr/bin/env python3
import json,sys
args=sys.argv[-1].split()
if args[-1]=='remove':
    raise SystemExit(0)
assert args[-3:-1]==['-DedicatedDesktop','-RunId']
data=json.load(open(args[-4]+'.json'))
data['inputPolicy']='dedicated-win10'
data['runId']=args[-1]
print(json.dumps(data))
""")
    fake.chmod(0o700)
