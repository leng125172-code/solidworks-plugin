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


def verify(master, actual, profile, code):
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
    matches = [line for line in lines if "".join(s["text"] for s in line["spans"]).strip() == code]
    if len(matches) != 2:
        raise ValueError("两处图号须为可提取的独立文字，且与预期完全一致")
    for name, box, sign in zip(NAMES[2:], boxes[2:], (-1, 1)):
        found = [line for line in matches if box.contains(pdf.Rect(line["bbox"]))]
        if len(found) != 1 or abs(found[0]["dir"][1]) > .0001 or found[0]["dir"][0]*sign < .9999:
            raise ValueError(name + "图号位置或角度不符")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("master", type=Path)
    parser.add_argument("actual", type=Path)
    parser.add_argument("code")
    parser.add_argument("--profiles", type=Path, required=True)
    parser.add_argument("--name", required=True)
    args = parser.parse_args()
    data = json.loads(args.profiles.read_text(encoding="utf-8-sig"))
    profile, = [p for p in data["profiles"] if p["name"] == args.name]
    with pdf.open(args.master) as master, pdf.open(args.actual) as actual:
        if len(master) != 1 or len(actual) != 1:
            raise ValueError("请逐张提供单页 PDF")
        verify(master[0], actual[0], profile, args.code)
    print("PASS 两块固定区及双图号位置、文字、方向。仍需人工复核可见性与工艺。")


if __name__ == "__main__":
    main()
