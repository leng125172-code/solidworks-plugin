"""Package only the checked product assembly, public defaults, setup and guide."""
import argparse
from hashlib import sha256
from pathlib import Path
from zipfile import ZipFile, ZIP_DEFLATED

HERE = Path(__file__).resolve().parent

def package(stage):
    dll = (stage/'SWPlateAssistant.dll').read_bytes()
    seed = (stage/'templates.json').read_bytes()
    if seed != (HERE.parent/'offline/templates.json').read_bytes():
        raise ValueError('Private or stale template defaults')
    files = {'SWPlateAssistant.dll':dll, 'templates.json':seed}
    manifest = ''.join(f'{sha256(data).hexdigest()}  {name}\n' for name,data in files.items())
    if (stage/'SHA256SUMS').read_text() != manifest:
        raise ValueError('Staging files changed')
    script = (HERE/'Setup.ps1').read_text()
    for token,content in [('@DLL_HASH@',dll),('@SEED_HASH@',seed)]:
        if script.count(token)!=1:
            raise ValueError('Invalid setup template')
        script = script.replace(token,sha256(content).hexdigest().upper())
    files['Setup.ps1'] = script.encode('utf-8-sig')
    files['README.md'] = (HERE/'README.md').read_bytes()
    target = stage/'SWPlateAssistant-candidate.zip'
    with ZipFile(target,'x',compression=ZIP_DEFLATED) as archive:
        for name,content in files.items():
            archive.writestr(name,content)
    with ZipFile(target) as archive:
        if archive.namelist()!=list(files) or any(archive.read(k)!=v for k,v in files.items()):
            raise ValueError('Archive mismatch')
    return target

if __name__=='__main__':
    parser=argparse.ArgumentParser()
    parser.add_argument('stage',type=Path)
    print(package(parser.parse_args().stage))
