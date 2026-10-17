"""Compare a PatientVision snapshot against the concept image.

Usage:
    python tools/compare_concept.py SNAPSHOT.png [OUT_DIR]

Produces in OUT_DIR (default: next to the snapshot):
    side_by_side.png   concept (rectified) | snapshot, both at 1080x1840
    blend.png          50/50 blend, to spot misalignment
    diff.png           absolute difference, amplified
    regions/*.png      per-region crops, concept above snapshot, 2x
and prints a per-region mean colour difference table (lower is closer).

The concept reference is Concept/concept_rectified.png: the original photo
(Concept/Screenshot 2026-09-25 210409.png) perspective-corrected to the screen rectangle.
"""
import os
import sys

from PIL import Image, ImageChops, ImageOps

HERE = os.path.dirname(os.path.abspath(__file__))
CONCEPT = os.path.normpath(os.path.join(HERE, "..", "..", "Concept", "concept_rectified.png"))
if not os.path.exists(CONCEPT):
    CONCEPT = r"E:\VLN_Project\PatientVision\Concept\concept_rectified.png"
W, H = 1080, 1840

# Region boxes as fractions of the screen (x0, y0, x1, y1); see docs/spec/visual-spec.md.
REGIONS = {
    "header": (0.0, 0.0, 1.0, 0.0425),
    "ecg_rows": (0.0, 0.0425, 0.668, 0.2042),
    "hr_block": (0.668, 0.0425, 1.0, 0.2042),
    "pleth_abp_rows": (0.0, 0.2042, 0.668, 0.3611),
    "spo2_abp_blocks": (0.668, 0.2042, 1.0, 0.3611),
    "cvp_pap_rows": (0.0, 0.3611, 0.668, 0.5185),
    "cvp_pap_blocks": (0.668, 0.3611, 1.0, 0.5185),
    "paw_flow_rows": (0.0, 0.5185, 0.668, 0.6759),
    "paw_flow_blocks": (0.668, 0.5185, 1.0, 0.6759),
    "co2_row": (0.0, 0.6759, 0.668, 0.7544),
    "co2_block": (0.668, 0.6759, 1.0, 0.7544),
    "other_bed": (0.0, 0.7544, 0.333, 0.8333),
    "cco_block": (0.668, 0.7544, 1.0, 0.8333),
    "temp": (0.0, 0.8333, 0.333, 0.9210),
    "svo2": (0.333, 0.8333, 0.668, 0.9210),
    "nbp": (0.668, 0.8333, 1.0, 0.9210),
    "smartkeys": (0.0, 0.915, 1.0, 1.0),
}


def load(path):
    return Image.open(path).convert("RGB").resize((W, H), Image.LANCZOS)


def correlation(a, b):
    """Pearson correlation of luminance: 1 = same structure regardless of contrast/brightness, 0 = unrelated."""
    xa, xb = list(a.convert("L").tobytes()), list(b.convert("L").tobytes())
    n = len(xa)
    ma, mb = sum(xa) / n, sum(xb) / n
    cov = sum((x - ma) * (y - mb) for x, y in zip(xa, xb))
    va = sum((x - ma) ** 2 for x in xa)
    vb = sum((y - mb) ** 2 for y in xb)
    return cov / (va * vb) ** 0.5 if va > 0 and vb > 0 else 0.0


def mean_abs(a, b):
    d = ImageChops.difference(a, b).convert("L")
    hist = d.histogram()
    total = sum(hist)
    return sum(i * n for i, n in enumerate(hist)) / max(1, total)


def main():
    if len(sys.argv) < 2:
        print(__doc__)
        return 2
    snap_path = sys.argv[1]
    out = sys.argv[2] if len(sys.argv) > 2 else os.path.dirname(os.path.abspath(snap_path))
    os.makedirs(os.path.join(out, "regions"), exist_ok=True)

    concept = load(CONCEPT)
    snap = load(snap_path)

    side = Image.new("RGB", (W * 2 + 20, H), (0, 0, 0))
    side.paste(concept, (0, 0))
    side.paste(snap, (W + 20, 0))
    side.save(os.path.join(out, "side_by_side.png"))
    Image.blend(concept, snap, 0.5).save(os.path.join(out, "blend.png"))
    ImageOps.autocontrast(ImageChops.difference(concept, snap)).save(os.path.join(out, "diff.png"))

    # The concept is a ~224 px wide photo upscaled ~4.8x: compare at the photo's resolution too, and
    # on luminance edges (structure) rather than raw colour, which the photo washes out.
    snap_photo = snap.resize((W // 5, H // 5), Image.BOX).resize((W, H), Image.BICUBIC)
    concept_photo = concept.resize((W // 5, H // 5), Image.BOX).resize((W, H), Image.BICUBIC)
    small_c = concept.resize((W // 5, H // 5), Image.BOX)
    small_s = snap.resize((W // 5, H // 5), Image.BOX)

    print(f"{'region':18} {'raw':>6} {'photo':>6} {'corr':>6}   (raw/photo: mean |diff|, lower is closer;"
          f" corr: structural correlation at photo resolution, 1 = identical layout)")
    for name, (x0, y0, x1, y1) in REGIONS.items():
        box = (int(x0 * W), int(y0 * H), int(x1 * W), int(y1 * H))
        a, b = concept.crop(box), snap.crop(box)
        print(f"{name:18} {mean_abs(a, b):6.1f} {mean_abs(concept_photo.crop(box), snap_photo.crop(box)):6.1f} "
              f"{correlation(small_c.crop(tuple(v // 5 for v in box)), small_s.crop(tuple(v // 5 for v in box))):6.2f}")
        w, h = a.size
        pair = Image.new("RGB", (w, h * 2 + 6), (255, 0, 255))
        pair.paste(a, (0, 0))
        pair.paste(b, (0, h + 6))
        pair.resize((w * 2, (h * 2 + 6) * 2), Image.LANCZOS).save(os.path.join(out, "regions", f"{name}.png"))
    print(f"{'overall':18} {mean_abs(concept, snap):6.1f} {mean_abs(concept_photo, snap_photo):6.1f} {correlation(small_c, small_s):6.2f}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
