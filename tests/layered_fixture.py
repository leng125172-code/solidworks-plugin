"""Synthetic text-only A3 sheet for parser tests. Never native CAD evidence."""
from pathlib import Path

import cairo


# Values for the B01–B10 probe, in model mm. Use the two-place display
# of the inclined slot coordinate only to exercise PDF transcription.
LABELS = {
    "M": "150 160 10 10 10 8 10 10 22 36 16 12 24 24 33 22 24 24 22 "
         "30° 4-R4贯穿 0 13 25 57 63 64.61 114 0 14 49 60 89 94 140",
    "B": "10 10 8 24 24 24 0 13 113 0 60 100",
    "S": "16 8 60°",
    "A1": "6 (10)",
    "A2": "7 (9)",
    "A3": "4 5 (11)",
    "A4": "5 6 (5)",
}


def write_fixture(path: Path) -> str:
    """Return sheet anchors as view,x,y,label with a bottom-left mm origin."""
    pt = 72 / 25.4
    pdf = cairo.PDFSurface(str(path), 420 * pt, 297 * pt)
    pdf.set_metadata(cairo.PDF_METADATA_CREATE_DATE, "2000-01-01T00:00:00Z")
    ctx = cairo.Context(pdf)
    ctx.scale(pt, pt)
    ctx.select_font_face("Noto Sans CJK SC")
    ctx.set_font_size(4)
    ctx.set_line_width(.25)
    ctx.rectangle(10, 10, 400, 277)
    ctx.rectangle(230, 231, 180, 56)
    ctx.stroke()

    def text(x, y, label):
        left, top, width, height, _, _ = ctx.text_extents(label)
        ctx.move_to(x - left - width / 2, 297 - y - top - height / 2)
        ctx.show_text(label)

    anchors = []
    for view, labels in LABELS.items():
        for label in labels.split():
            row, col = divmod(len(anchors), 10)
            x, y = 39 + 38 * col, 262 - 33 * row
            text(x, y, label)
            anchors.append(f"{view},{x:.3f},{y:.3f},{label}")
    for index, label in enumerate(("材质", "重量", "比例", "“图样名称”", "“图样代号”")):
        text(366, 58 - 10 * index, label)
    text(265, 38, "文字提取测试样张")
    pdf.finish()
    return "|".join(anchors)
