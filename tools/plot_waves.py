"""Plot waveform-engine dumps next to the matching concept rows.

Usage:
    set PV_DUMP_WAVES=C:\\temp\\waves
    dotnet test tests\\PatientVision.Core.Tests --filter WaveformDumpTests
    python tools/plot_waves.py C:\\temp\\waves [OUT_DIR]

Inputs (written by WaveformDumpTests): concept.csv (concept-default state, last 30 s of every
channel), rhythm_*.csv and resp_*.csv (gallery scenarios).

Outputs (OUT_DIR, default = the dump dir):
    waves_vs_concept.png  per concept row: concept crop | engine trace drawn concept-style
    waves_overlay.png     concept crop with the engine trace (magenta) drawn over it
    rhythm_gallery_N.png  every rhythm scenario (II, V1, Pleth, ABP, CVP) at the cardiac sweep speed
    resp_gallery_N.png    capnogram / ventilation scenarios at the respiratory sweep speed
and prints a per-row mismatch score (mean |dy| as a fraction of the row height; lower is closer).

Engine traces are placed like a frozen sweep (most recent data), shifted by up to one cycle so the
phase best matches the concept trace extracted from the image; the vertical scales below were
fitted on the concept (they are what the renderer should use to look like the concept).
"""
import csv
import glob
import os
import sys

import numpy as np
from PIL import Image, ImageDraw, ImageFont

HERE = os.path.dirname(os.path.abspath(__file__))
CONCEPT = os.path.normpath(os.path.join(HERE, "..", "..", "Concept", "concept_rectified.png"))
if not os.path.exists(CONCEPT):
    CONCEPT = r"E:\VLN_Project\PatientVision\Concept\concept_rectified.png"

TRACE_X0, TRACE_X1 = 0.016, 0.653   # trace span, fraction of the screen width
ROW_X1 = 0.655                      # wave area right edge
CARDIAC_PX_S, RESP_PX_S = 100.7, 29.5
BG = (0x2E, 0x3F, 0x45)
SS = 4                              # supersampling for anti-aliased lines
LINE = 2.6                          # trace width at 1x

# name, channel, row fy0, fy1, kind, colour, value -> fraction of row height (from the row top),
# stretch. The concept rows disagree on the cycle length (ABP / PAP show 6 beats where ECG shows 7;
# CO2 breathes slower than Paw), while the engine drives every row from one heart rate and one
# breath rate; `stretch` rescales time per row to that row's own concept period so the shapes can be
# compared cycle for cycle. It is a plotting aid only.
ROWS = [
    ("ECG I", "EcgI", 0.0425, 0.1247, "c", (0x2C, 0xF0, 0x43), lambda v: 0.63 - 0.22 * v, 1.0),
    ("ECG II", "EcgII", 0.1247, 0.2042, "c", (0x2C, 0xF0, 0x43), lambda v: 0.61 - 0.22 * v, 1.0),
    ("Pleth", "Pleth", 0.2042, 0.2821, "c", (0x19, 0xF5, 0xF5), lambda v: 0.80 - 0.51 * v, 1.01),
    ("ABP", "Abp", 0.2821, 0.3611, "c", (0xE3, 0x28, 0x3A), lambda v: 0.70 - (v - 80) / 40 * 0.38, 1.093),
    ("CVP", "Cvp", 0.3611, 0.4395, "c", (0x7C, 0xB8, 0xF8), lambda v: 0.50 - (v - 8.5) * 0.05, 0.99),
    ("PAP", "Pap", 0.4395, 0.5185, "c", (0xE7, 0xF2, 0x4A), lambda v: 0.79 - (v - 9) / 16 * 0.40, 1.085),
    ("Paw", "Paw", 0.5185, 0.5975, "r", (0xE0, 0xD7, 0xA1), lambda v: 0.68 - (v - 6) / 14 * 0.26, 0.965),
    ("Flow", "Flow", 0.5975, 0.6759, "r", (0x7A, 0x9D, 0xC5), lambda v: 0.49 - v * 0.0058, 0.975),
    ("CO2", "Co2", 0.6759, 0.7544, "r", (0xF5, 0xF5, 0x34), lambda v: 0.88 - (v - 2) / 36 * 0.61, 1.06),
]

GALLERY = [
    ("EcgII", (0x2C, 0xF0, 0x43), lambda v: 0.62 - 0.24 * v),
    ("EcgV1", (0x2C, 0xF0, 0x43), lambda v: 0.50 - 0.20 * v),
    ("Pleth", (0x19, 0xF5, 0xF5), lambda v: 0.85 - 0.62 * v),
    ("Abp", (0xE3, 0x28, 0x3A), lambda v: 0.92 - v / 160 * 0.84),
    ("Cvp", (0x7C, 0xB8, 0xF8), lambda v: 0.92 - v / 20 * 0.84),
]

RESP_GALLERY = [
    ("Paw", (0xE0, 0xD7, 0xA1), lambda v: 0.92 - v / 40 * 0.84),
    ("Flow", (0x7A, 0x9D, 0xC5), lambda v: 0.50 - v / 60 * 0.42),
    ("Co2", (0xF5, 0xF5, 0x34), lambda v: 0.92 - v / 50 * 0.84),
    ("Resp", (0xF0, 0xF0, 0xF0), lambda v: 0.92 - v * 0.84),
]


def load_csv(path):
    with open(path, newline="") as f:
        rows = list(csv.reader(f))
    header = rows[0]
    data = np.array([[float(x) if x not in ("NaN", "") else np.nan for x in r] for r in rows[1:]])
    return {name: data[:, i] for i, name in enumerate(header)}


def font(size):
    for name in ("arial.ttf", "DejaVuSans.ttf"):
        try:
            return ImageFont.truetype(name, size)
        except OSError:
            pass
    return ImageFont.load_default()


def concept_profile(img, fy0, fy1):
    """Centre line of the concept trace per pixel column (fraction of the row height) or NaN."""
    a = np.asarray(img).astype(float)
    h_img, w_img, _ = a.shape
    y0, y1 = int(fy0 * h_img), int(fy1 * h_img)
    crop = a[y0:y1, : int(ROW_X1 * w_img)]
    bg = np.median(crop, axis=1, keepdims=True)
    score = np.abs(crop - bg).sum(axis=2) + (crop.max(axis=2) - crop.min(axis=2))
    h = y1 - y0
    prof = np.full(crop.shape[1], np.nan)
    lo, hi = int(0.15 * h), int(0.97 * h)
    for x in range(int(0.08 * w_img), int(TRACE_X1 * w_img)):
        col = score[lo:hi, x]
        ys = np.nonzero(col > max(60, col.max() * 0.6))[0]
        if len(ys) and (ys.max() - ys.min()) < 0.12 * h:
            prof[x] = ((ys.min() + ys.max()) / 2 + lo) / h
    return prof


def column_profile(t, v, start, px_s, width, mapping):
    """Per-column centre of the engine trace for a window starting at `start` seconds."""
    col = np.floor((t - start) * px_s).astype(int)
    ok = (col >= 0) & (col < width) & np.isfinite(v)
    rel = mapping(v[ok])
    mn = np.full(width, np.inf)
    mx = np.full(width, -np.inf)
    np.minimum.at(mn, col[ok], rel)
    np.maximum.at(mx, col[ok], rel)
    prof = (mn + mx) / 2
    prof[~np.isfinite(prof)] = np.nan
    return prof


def best_start(t, v, px_s, mapping, target, x0_px):
    """Window start (s) whose trace best matches the concept profile, searched over the whole dump
    (so a window with the closest phase and without an ectopic beat is chosen)."""
    width = len(target) - x0_px
    tgt = target[x0_px:]
    span = width / px_s
    t_end = t[-1]
    best = (np.inf, t_end - span)
    for o in np.arange(0, t_end - t[0] - span, 1.0 / px_s):
        start = t_end - span - o
        prof = column_profile(t, v, start, px_s, width, mapping)
        d = np.abs(prof - tgt)
        d = d[np.isfinite(d)]
        if len(d) > 50:
            score = float(np.mean(d))
            if score < best[0]:
                best = (score, start)
    return best


def render_trace(width, height, t, v, start, px_s, mapping, colour, x_offset=0, bg=BG, line=LINE):
    img = Image.new("RGB", (width * SS, height * SS), bg)
    draw_trace(img, height, t, v, start, px_s, mapping, colour, x_offset, line)
    return img.resize((width, height), Image.LANCZOS)


def draw_trace(img, height, t, v, start, px_s, mapping, colour, x_offset, line):
    d = ImageDraw.Draw(img)
    x = (x_offset + (t - start) * px_s) * SS
    y = mapping(v) * height * SS
    w = img.width
    seg = []
    for xi, yi, vi in zip(x, y, v):
        if not np.isfinite(vi) or xi < x_offset * SS or xi > w:
            if len(seg) > 1:
                d.line(seg, fill=colour, width=int(line * SS), joint="curve")
            seg = []
            continue
        seg.append((float(xi), float(yi)))
    if len(seg) > 1:
        d.line(seg, fill=colour, width=int(line * SS), joint="curve")


def concept_rows(dump_dir, out_dir):
    concept = Image.open(CONCEPT).convert("RGB")
    cw, ch = concept.size
    data = load_csv(os.path.join(dump_dir, "concept.csv"))
    t = data["t"]
    x0 = int(TRACE_X0 * cw)
    x1 = int(TRACE_X1 * cw)
    row_w = int(ROW_X1 * cw)
    fnt = font(16)

    pairs, overlays = [], []
    print(f"{'row':8s} score")
    for name, chan, fy0, fy1, kind, colour, mapping, stretch in ROWS:
        y0, y1 = int(fy0 * ch), int(fy1 * ch)
        crop = concept.crop((0, y0, row_w, y1))
        h = y1 - y0
        px_s = (CARDIAC_PX_S if kind == "c" else RESP_PX_S) * stretch
        prof = concept_profile(concept, fy0, fy1)
        score, start = best_start(t, data[chan], px_s, mapping, prof[: x1], x0)
        print(f"{name:8s} {score:.3f}")

        ours = render_trace(row_w, h, t, data[chan], start, px_s, mapping, colour, x_offset=x0)
        ImageDraw.Draw(ours).text((6, 4), f"{name}  engine  (score {score:.3f})", fill=colour, font=fnt)
        lab = crop.copy()
        ImageDraw.Draw(lab).text((6, h - 20), f"{name}  concept", fill=(255, 255, 255), font=fnt)
        pair = Image.new("RGB", (row_w * 2 + 8, h), (0, 0, 0))
        pair.paste(lab, (0, 0))
        pair.paste(ours, (row_w + 8, 0))
        pairs.append(pair)

        big = crop.resize((row_w * SS, h * SS), Image.BICUBIC)
        draw_trace(big, h, t, data[chan], start, px_s, mapping, (255, 0, 255), x0, 1.2)
        overlays.append(big.resize((row_w, h), Image.LANCZOS))

    stack(pairs, os.path.join(out_dir, "waves_vs_concept.png"))
    stack(overlays, os.path.join(out_dir, "waves_overlay.png"))


def gallery(dump_dir, out_dir, pattern, channels, px_s, seconds, out_name, strip_h):
    """One block per scenario (its channels stacked), four blocks per page in a 2x2 grid:
    <out_name>_1.png, <out_name>_2.png, ..."""
    files = sorted(glob.glob(os.path.join(dump_dir, pattern)))
    if not files:
        return
    width = int(seconds * px_s)
    fnt = font(15)
    blocks = []
    for path in files:
        data = load_csv(path)
        t = data["t"]
        start = t[-1] - seconds
        name = os.path.splitext(os.path.basename(path))[0]
        strips = []
        for chan, colour, mapping in channels:
            if chan not in data:
                continue
            strip = render_trace(width, strip_h, t, data[chan], start, px_s, mapping, colour)
            ImageDraw.Draw(strip).text((6, 3), f"{name}  {chan}", fill=(230, 230, 230), font=fnt)
            strips.append(strip)
        blocks.append(stack_images(strips))
    for page, first in enumerate(range(0, len(blocks), 4), start=1):
        group = blocks[first:first + 4]
        bw = max(b.width for b in group)
        bh = max(b.height for b in group)
        sheet = Image.new("RGB", (2 * bw + 10, 2 * bh + 10), (0, 0, 0))
        for k, b in enumerate(group):
            sheet.paste(b, ((k % 2) * (bw + 10), (k // 2) * (bh + 10)))
        path = os.path.join(out_dir, f"{out_name}_{page}.png")
        sheet.save(path)
        print("wrote", path)


def stack_images(images):
    w = max(i.width for i in images)
    h = sum(i.height + 2 for i in images)
    out = Image.new("RGB", (w, h), (0, 0, 0))
    y = 0
    for i in images:
        out.paste(i, (0, y))
        y += i.height + 2
    return out


def stack(images, path):
    stack_images(images).save(path)
    print("wrote", path)


def main():
    if len(sys.argv) < 2:
        print(__doc__)
        return 2
    dump_dir = sys.argv[1]
    out_dir = sys.argv[2] if len(sys.argv) > 2 else dump_dir
    os.makedirs(out_dir, exist_ok=True)
    concept_rows(dump_dir, out_dir)
    gallery(dump_dir, out_dir, "rhythm_*.csv", GALLERY, CARDIAC_PX_S, 6.8, "rhythm_gallery", 96)
    gallery(dump_dir, out_dir, "resp_*.csv", RESP_GALLERY, RESP_PX_S, 23.3, "resp_gallery", 110)
    return 0


if __name__ == "__main__":
    sys.exit(main())
