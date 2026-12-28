"""Compare a local export to an approved page. No CAD or network access."""
import argparse
import json
from pathlib import Path

import pymupdf as pdf

MM = 72 / 25.4
NAMES = ("右上偏差与粗糙度", "左下技术要求", "左上倒置图号", "底部标题栏")


def regions(profile):
    if not profile.get("fourCorners"):
        raise ValueError("需要四角模板")
    w, h = profile["widthMm"], profile["heightMm"]
    boxes = []
    for name in NAMES:
        area, = [a for a in profile["reserved"] if a["name"].strip() == name]
        x, y = area["x"], h - area["y"]
        box = pdf.Rect(x, y-area["height"], x+area["width"], y)
        if box.is_empty or not pdf.Rect(0, 0, w, h).contains(box) or any(box.intersects(b) for b in boxes):
            raise ValueError("禁放区无效 " + name)
        boxes.append(box)
    cells = []
    for f in profile["fields"]:
        c = f.get("cell")
        if not c:
            continue
        x, y = c["x"], c["y"]
        rect = pdf.Rect(x, y, x+c["width"], y+c["height"])
        if any((rect & other).width > 1e-8 and (rect & other).height > 1e-8 for other in cells):
            raise ValueError("标题栏文字区重叠")
        cells.append(rect)
    sources = []
    for i, position in enumerate(("左上", "底部"), 2):
        field, = [f for f in profile["fields"] if f.get("numberPosition") == position]
        sources.append(field["property"].strip())
        cell = field.get("cell")
        if cell:
            x, y = cell["x"], h - cell["y"]
            box = pdf.Rect(x, y-cell["height"], x+cell["width"], y)
            if box.is_empty or not boxes[i].contains(box):
                raise ValueError("图号单元格越界")
            boxes[i] = box
    if not sources[0] or sources[0] != sources[1]:
        raise ValueError("两处图号必须使用同一属性")
    return [b * pdf.Matrix(MM, MM) for b in boxes]


def check_fields(profile, lines, values):
    fields = [f for f in profile["fields"] if not f.get("numberPosition")]
    targets = [f["target"].strip() for f in fields]
    if (not isinstance(values, dict) or not values or set(values) != set(targets)
            or len(targets) != len(set(targets))):
        raise ValueError("请逐项提供全部非图号映射的预期文字")
    title, = [a for a in profile["reserved"] if a["name"].strip() == NAMES[3]]
    def box(a):
        y = profile["heightMm"] - a["y"]
        return pdf.Rect(a["x"], y-a["height"], a["x"]+a["width"], y) * pdf.Matrix(MM, MM)
    for target, field in zip(targets, fields):
        value = values[target]
        if not isinstance(value, str) or not value.strip() or value != value.strip():
            raise ValueError("预期值缺失或格式错误 " + target)
        if not field.get("cell"):
            raise ValueError("缺少标题栏单元格 " + target)
        cell = box(field["cell"])
        if cell.is_empty or not box(title).contains(cell):
            raise ValueError("超出底部标题栏 " + target)
        hits = [line for line in lines if cell.intersects(pdf.Rect(line["bbox"]))]
        if (len(hits) != 1 or not cell.contains(pdf.Rect(hits[0]["bbox"]))
                or "".join(s["text"] for s in hits[0]["spans"]).strip() != value):
            raise ValueError("标题栏内容或位置错误 " + target)


def verify(master, actual, profile, code, values=None):
    boxes = regions(profile)
    if not code.strip() or code != code.strip():
        raise ValueError("预期图号不能为空或带首尾空格")
    for page in (master, actual):
        if page.rotation or any(abs(a/MM-profile[k]) > .05 for a, k in
                                [(page.rect.width, "widthMm"), (page.rect.height, "heightMm")]):
            raise ValueError("纸幅或页面旋转不符")
    for name, box in zip(NAMES[:2], boxes[:2]):
        def raster(page):
            return page.get_pixmap(dpi=254, clip=box, colorspace=pdf.csGRAY).samples
        reference = raster(master)
        if min(reference) > 128 or reference != raster(actual):
            raise ValueError(name + "与核准页不符或为空")
    lines = [line for block in actual.get_text("dict", flags=0)["blocks"]
             for line in block.get("lines", [])]
    if values is not None:
        check_fields(profile, lines, values)
    matches = [line for line in lines if "".join(s["text"] for s in line["spans"]).strip() == code]
    if len(matches) != 2:
        raise ValueError("两处图号须为可提取的独立文字，且与预期完全一致")
    for name, box, sign in zip(NAMES[2:], boxes[2:], (-1, 1)):
        found = [line for line in matches if box.contains(pdf.Rect(line["bbox"]))]
        if len(found) != 1 or abs(found[0]["dir"][1]) > .0001 or found[0]["dir"][0]*sign < .9999:
            raise ValueError(name + "图号位置或角度不符")
        position = "左上" if sign < 0 else "底部"
        if any(f.get("numberPosition") == position and f.get("cell") for f in profile["fields"]):
            if any(line is not found[0] and box.intersects(pdf.Rect(line["bbox"]))
                   and any(s["text"].strip() for s in line["spans"]) for line in lines):
                raise ValueError(name + "图号单元格存在其他文字")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("master", type=Path)
    parser.add_argument("actual", type=Path)
    parser.add_argument("code")
    parser.add_argument("--profiles", type=Path, required=True)
    parser.add_argument("--name", required=True)
    parser.add_argument("--values", type=Path, help="全部非图号映射的预期文字 JSON，按注释名索引")
    args = parser.parse_args()
    values = None
    if args.values:
        values = json.loads(args.values.read_text(encoding="utf-8-sig"))
        if not isinstance(values, dict):
            raise ValueError("预期文字必须为对象")
    data = json.loads(args.profiles.read_text(encoding="utf-8-sig"))
    profile, = [p for p in data["profiles"] if p["name"] == args.name]
    with pdf.open(args.master) as master, pdf.open(args.actual) as actual:
        if len(master) != 1 or len(actual) != 1:
            raise ValueError("请逐张提供单页 PDF")
        verify(master[0], actual[0], profile, args.code, values)
    if values:
        print("PASS 标题栏逐格核对", len(values))
    print("PASS 两块固定区及双图号位置、文字、方向。仍需人工复核可见性与工艺。")


if __name__ == "__main__":
    main()
