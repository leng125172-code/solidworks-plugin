"""Compare a native H13 diagnostic export against the pinned R2 page, never release it."""
import argparse
from hashlib import sha256
import json
import math
from pathlib import Path
import re
import subprocess
from tempfile import TemporaryDirectory

import cairo
from h13_proof import AXES, preview
from print_h13 import _data
from check_slots import segments

REFERENCE = Path(__file__).resolve().parents[1] / "docs/PrintReference.pdf"
MASTER = "58cff143526101e58bd1a23d248bffe6bbf15a1b8894ea661d5c428602860a0a"
PDF = "H13-preview-only.pdf"
TRACE = "H13-review-only.txt"
SECTION_LOG = "H13-axes-only.txt"
REOPENED_LOG = "H13-reopened-only.txt"


def coverage(trial):
    # An axis is covered only by a real callout on its mouth. A separate
    # pilot at the rear counterbore is not a second hole.
    seen=set()
    rims=trial["h13CalloutRims"]
    for rim in rims.split("/") if rims else []:
        x,y,d=rim.split(",")
        key=x+"_"+y
        if key not in AXES or rim in seen:
            raise ValueError("unmatched or repeated callout rim")
        diameter=AXES[key].split(" ")[1].split(">")[0]
        if d!=diameter and rim!="15,45,7":
            raise ValueError("wrong mouth diameter")
        seen.add(rim)
    return [f"H{i:02d}" for i,(key,shape) in enumerate(AXES.items(),1)
            if key.replace("_",",")+","+shape.split(" ")[1].split(">")[0] not in seen]


def leader_issues(trial,lines):
    """Match actual SW PDF segments to the 1:1 projected rims, in paper mm."""
    coverage(trial)
    left,bottom,right,top=map(float,trial["h13ViewBoxesMm"].split("/")[0].split(","))
    def inside(p):
        # PDF quantization may put either end of a stock edge just outside
        # the model envelope. All H13 rims are at least 7.5 mm inside.
        return left+.5<=p[0]<=right-.5 and 297-top+.5<=p[1]<=297-bottom-.5
    holes={}
    _,walls=_data()
    for i,key in enumerate(AXES,1):
        x,y=map(int,key.split("_"))
        holes[x,y]=(f"H{i:02d}",(left+x,297-bottom-y),max(max(p[2:]) for p in walls[x,y])/2)
    # A leader has an endpoint at the rim and an external elbow terminating
    # in a horizontal shelf. Exclude ordinate witnesses and centre marks.
    shelves=[end for a,b in lines if abs(a[1]-b[1])<.08 and abs(a[0]-b[0])>5 for end in (a,b)]
    leads=[(p,q) for a,b in lines for p,q in ((a,b),(b,a))
           if inside(p) and not inside(q) and abs(p[1]-q[1])>.1
           and any(math.dist(q,s)<.12 for s in shelves)]
    issues=[]
    if len(leads)!=len(trial["h13CalloutRims"].split("/")):
        issues.append(f"PDF 引线段数量与孔注不一致，检测到 {len(leads)} 条")
    for rim in trial["h13CalloutRims"].split("/"):
        x,y,d=map(float,rim.split(","))
        name,centre,_=holes[x,y]
        hits=[(p,q) for p,q in leads if abs(math.dist(p,centre)-d/2)<.28]
        if len(hits)!=1:
            issues.append(f"{name} Ø{d:g} 未确认唯一引线")
            continue
        a,b=hits[0]
        dx,dy=b[0]-a[0],b[1]-a[1]
        for other,c,r in holes.values():
            if other==name:
                continue
            t=max(0,min(1,((c[0]-a[0])*dx+(c[1]-a[1])*dy)/(dx*dx+dy*dy)))
            if math.dist(c,(a[0]+dx*t,a[1]+dy*t))<r+.25:
                issues.append(f"{name} 引线穿过或紧贴 {other} 孔口")
    return issues


def check_references(trial):
    # Independent, digest-pinned axial profiles in mm from the design face.
    _,walls=_data()
    def stock(x,y):
        _,end,_,end_d=walls[x,y][-1]
        if end_d!=0:
            raise ValueError("missing drill tip")
        return 20-end
    expected={"A":[stock(75,15),stock(105,15)], "B":[walls[45,45][0][1]], "C":[stock(75,75)]}
    for letter,values in expected.items():
        rows=trial.get("h13Section"+letter,"").split(";")
        if len(rows)!={"A":8,"B":8,"C":1}[letter]:
            raise ValueError("section count "+letter)
        actual=[]
        names=set()
        for row in rows:
            name,value,reference,text=row.split(":",3)
            if not name or name in names or reference not in ("True","False"):
                raise ValueError("invalid dimension "+letter)
            names.add(name)
            if reference=="True":
                actual.append((float(value),text.replace(",", ".")))
        if len(actual)!=len(values):
            raise ValueError("reference count "+letter)
        for (mm,printed),target in zip(sorted(actual),sorted(values)):
            if not math.isclose(mm,target,abs_tol=1e-6) or printed not in (f"{target:.2f}",f"({target:.2f})",f"(|{target:.2f}|)"):
                raise ValueError("reference value "+letter)


def blockers(trial):
    missing=coverage(trial)
    issues=[]
    # The seven-view diagnostic export is a single sheet. Its back view and
    # sections may prove geometry, but cannot be part of the R2 main sheet.
    if trial.get("h13Views")!="3" or len(trial.get("h13Dimensions","").split("/"))!=3:
        issues.append("主图须仅含主视、右侧侧视和右下轴测，背视及轴剖另验")
    if missing:
        issues.append("主视缺少孔口引线 "+"、".join(missing))
    if "15,45,7" in trial["h13CalloutRims"].split("/"):
        issues.append("H05 通孔另有引线，未合为一条")
    if trial.get("h13HiddenViews")!="visible/visible/visible":
        issues.append("主视、侧视或轴测未确认显示隐藏线")
    if trial.get("h13ReviewButton")!="available":
        issues.append("原生复核未允许另存")
    try:
        check_references(trial)
    except ValueError as err:
        issues.append("轴剖参考尺寸未核实 "+str(err))
    return issues


def check_section_log(path,trial):
    if path.is_symlink() or not path.is_file():
        raise ValueError("missing section evidence")
    raw=path.read_bytes()
    if sha256(raw).hexdigest()!=trial["h13AxesSha256"]:
        raise ValueError("section digest mismatch")
    records=sorted(raw.decode("utf-8-sig").splitlines())
    # TrialState.ps1 writes an ASCII transport. Only compare that projection
    # to output.log. Verify degree and through symbols in the original bytes.
    transport=[s.encode("ascii","replace").decode("ascii") for s in records]
    if transport!=[k+"="+trial["h13Section"+k] for k in "ABC"]:
        raise ValueError("section record mismatch")
    original={"h13Section"+s[0]:s[2:] for s in records}
    check_references(original)
    design,walls=_data()
    shoulder=walls[105,15]
    steps=walls[75,45]
    taper=walls[105,45][0]
    angles=[float(design[11][-2].split("@")[-1]),float(design[11][14])]
    for letter,depths,diameters,through,degrees in (
        ("A",[shoulder[0][1],shoulder[2][1]],[shoulder[0][2],shoulder[2][2]],[],angles),
        ("B",[p[1] for p in steps[:-1]],[p[2] for p in steps[:-1]]+list(taper[2:]),[steps[-1][2]],[]),
    ):
        expected={f"{n:g}":n for n in depths}
        expected.update({f"<MOD-DIAM>{n:g}贯穿":n for n in through})
        # Native probe records SystemValue * 1000 for all dimensions, including radians.
        expected.update({f"{n:g}°":math.radians(n)*1000 for n in degrees})
        expected=list(expected.items())+[(f"<MOD-DIAM>{n:g}",n) for n in diameters]
        for row in original["h13Section"+letter].split(";"):
            _,value,reference,text=row.split(":",3)
            if reference=="True":
                continue
            printed="".join(text.replace("|","").split())
            match=next((pair for pair in expected if pair[0]==printed and
                        math.isclose(float(value),pair[1],abs_tol=1e-6)),None)
            if match is None:
                raise ValueError("section display "+letter)
            expected.remove(match)
        if expected:
            raise ValueError("missing section dimensions "+letter)
    return records


def check_review(path,trial):
    if path.is_symlink() or not path.is_file() or sha256(path.read_bytes()).hexdigest()!=trial["h13ReviewSha256"]:
        raise ValueError("review digest mismatch")
    header,*details=path.read_text(encoding="utf-8-sig").splitlines()
    hit=re.fullmatch(r"approved=(True|False) count=(\d+) issues=(\d+) marks=(\d+) warnings=(\d+)",header)
    if not hit or (hit[1]=="True")!=(trial["h13ReviewButton"]=="available"):
        raise ValueError("review state mismatch")
    counts=trial["h13Dimensions"].split("/")
    separate=trial.get("h13Views")=="3"
    if (len(counts)!=(3 if separate else 7) or int(hit[4])!=(0 if separate else 17) or
            int(hit[2])!=sum(map(int,counts)) or int(hit[3])!=len(details) or
            (hit[1]=="True" and int(hit[3])!=0)):
        raise ValueError("review count mismatch")



def check_file(path, trial):
    if path.is_symlink() or not path.is_file() or sha256(path.read_bytes()).hexdigest() != trial.get("h13PreviewSha256"):
        raise ValueError("preview digest mismatch")
    info = subprocess.check_output(["pdfinfo", path], text=True)
    size = re.search(r"^Page size:\s+([\d.]+) x ([\d.]+) pts", info, re.M)
    if not (re.search(r"^Pages:\s+1\s*$", info, re.M) and size and
            all(abs(float(pt)*25.4/72-mm) < .2 for pt,mm in zip(size.groups(),(420,297)))):
        raise ValueError("expected one A3 landscape sheet")


def bind(model, run, probe, fetch):
    proof = preview(model, run, probe)
    raw = (run/"output.log").read_bytes()
    if sha256(raw).hexdigest()!=proof["log"]:
        raise ValueError("report changed")
    trial = json.loads(raw.decode("utf-8-sig"))["trial"]
    fixture = trial.get("fixtureId","")
    if not (re.fullmatch("[a-f0-9]{32}",fixture) and trial.get("h13SheetMm")=="420x297" and
            trial.get("h13ReviewButton") in ("available","blocked") and
            re.fullmatch("[0-9a-f]{64}",trial.get("h13PreviewSha256",""))):
        raise ValueError("missing native export or review evidence")
    if (trial.get("h13X")!="0,15,45,75,105,120" or trial.get("h13Y")!="0,15,45,75,90" or
            not re.fullmatch("[0-9a-f]{64}",trial.get("h13ReviewSha256",""))):
        raise ValueError("missing coordinate or review evidence")
    files=[(PDF,check_file),(TRACE,check_review)]
    if trial.get("h13Views")=="3":
        files.append((SECTION_LOG,check_section_log))
        if "h13ReopenedSha256" in trial:
            def check_reopened(path,trial):
                after=check_section_log(path,dict(trial,h13AxesSha256=trial["h13ReopenedSha256"]))
                # Compare sorted Unicode lines, not the lossy ASCII transport.
                if after!=check_section_log(run/SECTION_LOG,trial):
                    raise ValueError("reopened section records changed")
            files.append((REOPENED_LOG,check_reopened))
    for name,validate in files:
        path=run/name
        if path.is_symlink():
            raise ValueError("linked evidence")
        if fetch and not path.exists():
            with TemporaryDirectory(dir=run) as tmp:
                copied=Path(tmp)/name
                subprocess.run(["scp","-q","-o","BatchMode=yes","-o","ConnectTimeout=8",
                    f"win10:AppData/Local/SWOffline/fixtures/{fixture}/{name}",copied],check=True)
                validate(copied,trial)
                path.hardlink_to(copied)
        validate(path,trial)
    return proof,trial


def compare(model, run, probe, fetch=False, diagnostic=False):
    if sha256(REFERENCE.read_bytes()).hexdigest()!=MASTER:
        raise ValueError("recheck R2 master")
    proof,trial=bind(model,run,probe,fetch)
    missing=coverage(trial)
    target=run/"R2-vs-native-preview.pdf"
    with TemporaryDirectory(dir=run) as tmp:
        tmp=Path(tmp)
        subprocess.run(["pdfseparate","-f","5","-l","5",REFERENCE,tmp/"R2-%d.pdf"],check=True)
        sources=[tmp/"R2-5.pdf",run/PDF]
        cover=tmp/"review.pdf"
        surface=cairo.PDFSurface(str(cover),1240,620)
        c=cairo.Context(surface)
        c.set_source_rgb(.94,.95,.96)
        c.paint()
        c.select_font_face("Noto Sans CJK SC")
        def label(x,y,title,size=14):
            c.set_source_rgb(.08,.17,.25)
            c.set_font_size(size)
            c.move_to(x,y)
            c.show_text(title)
        label(28,34,"十二孔板    /    版式对照",23)
        label(703,33,"SOLIDWORKS 2021 SP5.1    ·    探针 "+proof["probe"][:8]+"    ·    运行 "+proof["run"][:8])
        for i,path in enumerate(sources):
            x=28+602*i
            label(x,68,["01    试印参考    /    REF-05-R2","02    原生预览    /    测试副本已放弃，禁止投产"][i],16)
            subprocess.run(["pdftocairo","-singlefile","-png","-r","150",path,tmp/str(i)],check=True)
            img=cairo.ImageSurface.create_from_png(str(tmp/f"{i}.png"))
            c.save()
            c.translate(x,83)
            scale=582/img.get_width()
            c.scale(scale,scale)
            c.set_source_surface(img)
            c.paint()
            c.restore()
        gate="复核窗口已拦截另存" if trial["h13ReviewButton"]=="blocked" else "复核窗口提供另存选项，未执行交付"
        label(28,530,"本次状态    /    "+gate+"。第 2、3 页为原尺寸 A3，可逐页放大核对。",16)
        label(28,562,"主视孔口关联覆盖 "+str(12-len(missing))+"/12    ·    "+
              ("缺少原生孔注  "+"、".join(missing) if missing else "十二处孔口均有原生孔注")+
              ("    ·    H05 反面沉孔与通孔分用两条引线" if "15,45,7" in trial["h13CalloutRims"].split("/") else ""))
        findings=(run/TRACE).read_text(encoding="utf-8-sig").splitlines()[1:]
        label(28,594,f"复核记录    /    共 {len(findings)} 项问题，其中 {sum(s.startswith('P03 ') for s in findings)} 项尺寸显示需核实，"+
              f"{sum(s.startswith('文字压线或净距不足') for s in findings)} 项文字压线或净距不足。仍须核对加工面、引线归属、虚线和剖面。")
        surface.finish()
        subprocess.run(["pdfunite",cover,*sources,tmp/"out.pdf"],check=True)
        (tmp/"out.pdf").replace(target)
        svg=tmp/"native.svg"
        subprocess.run(["pdftocairo","-svg",run/PDF,svg],check=True)
        issues=blockers(trial)+leader_issues(trial,list(segments(svg)))
    if issues and not diagnostic:
        raise SystemExit(f"{target}\nH13 R2 未通过。"+"。".join(issues))
    return target


if __name__=="__main__":
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("model",type=Path)
    parser.add_argument("run",type=Path)
    parser.add_argument("probe")
    parser.add_argument("--fetch",action="store_true",help="fetch only the verified synthetic preview from win10")
    parser.add_argument("--diagnostic",action="store_true",help="generate comparison only, do not use as acceptance")
    print(compare(**vars(parser.parse_args())))
