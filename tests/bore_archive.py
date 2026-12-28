"""Archive one self-built bores probe run. Historical files never qualify as pairs."""
from datetime import datetime
from hashlib import sha256
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import tempfile

from check_drawing import require
from offline_host import host_alias


FILES = {
    "beforePartHash": ("before/demo.SLDPRT", "before/demo.SLDPRT"),
    "beforeDrawingHash": ("bores.SLDDRW", "before/bores.SLDDRW"),
    "beforePdfHash": ("bores.pdf", "before/bores.pdf"),
    "afterPartHash": ("demo.SLDPRT", "after/demo.SLDPRT"),
    "afterDrawingHash": ("updated.SLDDRW", "after/updated.SLDDRW"),
    "afterPdfHash": ("updated.pdf", "after/updated.pdf"),
    "hitPdfHash": ("neighbor-hit.pdf", "neighbor-hit.pdf"),
    "clearPdfHash": ("neighbor-clear.pdf", "neighbor-clear.pdf"),
}
LEGACY = ("beforeDrawingHash", "beforePdfHash", "afterPartHash", "hitPdfHash", "clearPdfHash")


def bindings(data, historical):
    trial = data["trial"]
    require(re.fullmatch("[0-9a-f]{32}", data["runId"]) and
            re.fullmatch("[0-9a-fA-F]{64}", data["probeHash"]), "run and DLL")
    require(data.get("probeCleanup") is True and data.get("monitorPids")==[] and
            data.get("monitorsBefore")==0 and type(data.get("monitorCorePercent")) in (int,float)
            and 0<=data["monitorCorePercent"]<50, "monitor and cleanup")
    if historical:
        require(not set(FILES).intersection(trial), "legacy only")
        return LEGACY
    hashes = [trial.get(k) for k in FILES]
    require(all(isinstance(h,str) and re.fullmatch("[0-9a-f]{64}",h) for h in hashes)
            and len(set(hashes))==len(hashes), "missing or repeated snapshot digest")
    return tuple(FILES)


def check_file(path, key, data, historical):
    raw = path.read_bytes()
    digest = sha256(raw).hexdigest()
    require(historical or digest==data["trial"][key], "snapshot mismatch "+key)
    if path.suffix==".pdf":
        info = subprocess.check_output(["pdfinfo","-isodates",path],text=True,
                                       env={**os.environ,"LC_ALL":"C"})
        def field(name):
            return next((line.split(":",1)[1].strip() for line in info.splitlines()
                         if line.startswith(name+":")), "")
        require(field("Pages")=="1" and field("Creator")=="SOLIDWORKS 2021 SP5.1 (2021301)",
                "native PDF version")
        stamp = datetime.fromisoformat(field("CreationDate"))
        require(stamp.tzinfo and datetime.fromisoformat(data["startedAt"]).replace(microsecond=0)
                <=stamp<=datetime.fromisoformat(data["trialEnded"]), "PDF outside recorded session")
    else:
        require(len(raw)>1024 and not raw.startswith(b"%PDF"), "empty or misfiled CAD artifact")
    return digest


def capture(root, data, historical=False):
    from check_views import verify, check_neighbor, words, check_sheet
    fixture = verify(data,"bores")
    keys = bindings(data,historical)
    run = root/"runs"/("bores-"+data["runId"])
    log = (run/"output.log").read_bytes()
    require(json.loads(log.decode("utf-8-sig"))==data, "archived run mismatch")
    target = run/("historical-incomplete" if historical else "native")
    with tempfile.TemporaryDirectory(dir=run) as tmp:
        stage=Path(tmp)/"archive"
        stage.mkdir()
        hashes={}
        for key in keys:
            remote,local=FILES[key]
            path=stage/local
            path.parent.mkdir(exist_ok=True)
            source=f"{host_alias()}:AppData/Local/SWOffline/fixtures/{fixture}/{remote}"
            subprocess.run(["scp","-q","-o","BatchMode=yes",source,str(path)],check=True)
            hashes[local]=check_file(path,key,data,historical)
            if key in ("hitPdfHash","clearPdfHash"):
                check_neighbor(words(path),key=="hitPdfHash")
            elif key.endswith("PdfHash"):
                check_sheet(path,"bores5" if key=="afterPdfHash" else "bores","8")
        report=dict(runId=data["runId"],fixtureId=fixture,probeHash=data["probeHash"],
                    revision=data["revision"],entry="bores probe",sha256=hashes,
                    logSha256=sha256(log).hexdigest(),snapshotHashesVerified=not historical,
                    missing=["before/demo.SLDPRT","after/updated.SLDDRW","after/updated.pdf"] if historical else [])
        (stage/"manifest.json").write_text(json.dumps(report,indent=2)+"\n")
        if target.exists():
            require(all((target/p.relative_to(stage)).read_bytes()==p.read_bytes()
                        for p in stage.rglob("*") if p.is_file()), "archive changed")
        else:
            stage.rename(target)
        if not historical:
            for name in ("before/bores.pdf","neighbor-hit.pdf","neighbor-clear.pdf"):
                src=target/name
                temp=Path(tmp)/src.name
                shutil.copyfile(src,temp)
                temp.replace(root/src.name)
    print("Historical only, incomplete snapshots:" if historical else "Verified snapshots:",target)
