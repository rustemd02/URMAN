"""Produce photo-back layouts from authored captions and the game's OFL fonts.

SVG uses font outlines because the game's SVG importer does not require a text
layout engine. Captions remain editable in photos.spec.json and the album UI.
Only a new output directory is accepted; existing art is never overwritten.
"""
from __future__ import annotations

import argparse
import hashlib
import json
from pathlib import Path
import xml.etree.ElementTree as ET

from fontTools.pens.svgPathPen import SVGPathPen
from fontTools.pens.transformPen import TransformPen
from fontTools.ttLib import TTFont

SVG = "http://www.w3.org/2000/svg"
ET.register_namespace("", SVG)


def digest(path: Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest()


def produce(output: Path) -> None:
    root = Path(__file__).resolve().parents[3]
    source = root / "content/campaigns/urman.fullgame/photoworlds-sources/photos.spec.json"
    font_path = root / "game/assets/fonts/PT_Sans-Web-Regular.ttf"
    hand_path = font_path.with_name("Caveat-Variable.ttf")
    license_path = root / "game/assets/fonts/OFL.txt"
    photos = json.loads(source.read_text(encoding="utf-8"))["photos"]
    if len(photos) != 13 or len({p["id"] for p in photos}) != 13:
        raise ValueError("This version produces the thirteen authored photo backs.")
    if output.exists():
        raise FileExistsError(f"Refusing to overwrite art: {output}")
    printed = TTFont(font_path)
    hand = TTFont(hand_path)
    hand_weight = 600
    output.mkdir(parents=True)
    records = []
    for photo in photos:
        caption = photo["back_text_ru"]
        if not caption.strip():
            raise ValueError(f"Empty authored caption: {photo['id']}")
        # Only the forest print is identified by Marat's handwriting in dialogue.
        handwritten = photo["id"] == "P-FOREST"
        font = hand if handwritten else printed
        cmap = font.getBestCmap()
        missing = sorted({c for c in caption if ord(c) not in cmap})
        if missing:
            raise ValueError(f"Missing caption glyphs for {photo['id']}: {missing}")
        glyphs = font.getGlyphSet(location={"wght": hand_weight} if handwritten else None)
        scale = (170.0 if handwritten else 65.0) / font["head"].unitsPerEm
        pen = SVGPathPen(glyphs, ntos=(lambda n: str(round(n, 1))) if handwritten else str)
        advance = 0
        for i, char in enumerate(caption):
            name = cmap[ord(char)]
            if handwritten:
                # Use Caveat's own alternate forms for repeated letters.
                alternate = name + ("", ".ss01", ".ss02")[caption.count(char, 0, i) % 3]
                if alternate in glyphs:
                    name = alternate
            glyph = glyphs[name]
            glyph.draw(TransformPen(pen, (1, 0, 0, 1, advance, 0)))
            advance += glyph.width
        if advance * scale > 1520:
            raise ValueError(f"Caption exceeds the print-safe width: {photo['id']}")
        svg = ET.Element(f"{{{SVG}}}svg", {
            "width": "1800", "height": "1200", "viewBox": "0 0 1800 1200",
        })
        ET.SubElement(svg, f"{{{SVG}}}title").text = caption
        ET.SubElement(svg, f"{{{SVG}}}metadata").text = json.dumps({
            "photo_id": photo["id"], "author_caption": caption,
            "source_kind": "fictional_game_print_layout", "physical_size_mm": [150, 100],
        }, ensure_ascii=False)
        ET.SubElement(svg, f"{{{SVG}}}rect", {
            "width": "1800", "height": "1200", "fill": "#eee5d1",
        })
        placement = "translate(180 700) rotate(-2)" if handwritten else "translate(140 780)"
        ET.SubElement(svg, f"{{{SVG}}}path", {
            "d": pen.getCommands(), "fill": "#38475c" if handwritten else "#554b40",
            "transform": f"{placement} scale({scale} {-scale})",
        })
        path = output / (photo["id"].lower() + "-back.svg")
        ET.ElementTree(svg).write(path, encoding="utf-8", xml_declaration=True)
        record = {
            "photo_id": photo["id"], "caption": caption, "file": path.name,
            "sha256": digest(path), "dimensions_px": [1800, 1200],
            "physical_size_mm": [150, 100], "caption_width_px": advance * scale,
        }
        if handwritten:
            record.update({
                "font": str(hand_path.relative_to(root)), "font_sha256": digest(hand_path),
                "font_license": str(hand_path.with_name("OFL-Caveat.txt").relative_to(root)),
                "font_weight": hand_weight,
            })
        records.append(record)
    manifest = {
        "schema": "urman-photo-back-layouts/v1", "records": records,
        "source": str(source.relative_to(root)), "source_sha256": digest(source),
        "generator": str(Path(__file__).resolve().relative_to(root)),
        "generator_sha256": digest(Path(__file__)),
        "font": str(font_path.relative_to(root)), "font_sha256": digest(font_path),
        "font_license": str(license_path.relative_to(root)), "missing_glyphs": [],
        "method": "PT Sans unless overridden per record; outlines from exact authored caption, no translation",
        "rights": "Original fictional print layout, licensed unchanged font; no archive authenticity claim",
        "remaining": "Protected album view and author art/language acceptance; other photo representations",
    }
    (output / "manifest.json").write_text(json.dumps(manifest, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(f"Produced {len(records)} photo backs in {output}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output-dir", type=Path, required=True)
    produce(parser.parse_args().output_dir.resolve())
