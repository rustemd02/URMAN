"""Make the approved player's 2K GLB sibling without re-exporting geometry."""

from __future__ import annotations

import copy
import hashlib
import io
import json
import struct
from pathlib import Path

from PIL import Image


ASSET_DIR = Path(__file__).resolve().parent
ROOT = Path(__file__).resolve().parents[5]
SOURCE = ASSET_DIR / "aidar-meshy-player-body-v1.glb"
OUTPUT = ROOT / "game/assets/generated/aidar-player-body-meshy-v1.glb"
MANIFEST = ASSET_DIR / "aidar-meshy-player-body-v1.manifest.json"


def sha256(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


def run() -> None:
    source = SOURCE.read_bytes()
    magic, version, total = struct.unpack_from("<III", source)
    assert (magic, version, total) == (0x46546C67, 2, len(source))
    json_size, json_type = struct.unpack_from("<II", source, 12)
    assert json_type == 0x4E4F534A
    document = json.loads(source[20:20 + json_size])
    bin_size, bin_type = struct.unpack_from("<II", source, 20 + json_size)
    assert bin_type == 0x004E4942
    binary = source[28 + json_size:28 + json_size + bin_size]
    output_document = copy.deepcopy(document)
    image_views = {image["bufferView"] for image in document["images"]}
    assert len(document["buffers"]) == 1 and "uri" not in document["buffers"][0]
    assert all(image["mimeType"] == "image/png" for image in document["images"])
    assert all(accessor.get("bufferView") not in image_views for accessor in document["accessors"])

    output_binary = bytearray()
    images = []
    preserved = 0
    for index, view in enumerate(document["bufferViews"]):
        assert view["buffer"] == 0
        start = view.get("byteOffset", 0)
        payload = binary[start:start + view["byteLength"]]
        if index in image_views:
            image = Image.open(io.BytesIO(payload))
            dimensions_before = list(image.size)
            image.thumbnail((2048, 2048), Image.Resampling.LANCZOS)
            encoded = io.BytesIO()
            image.save(encoded, format="PNG", optimize=True)
            payload = encoded.getvalue()
            images.append({"buffer_view": index, "before": dimensions_before,
                           "after": list(image.size), "sha256": sha256(payload)})
        else:
            preserved += 1
        output_binary.extend(b"\0" * ((-len(output_binary)) % 4))
        output_document["bufferViews"][index]["byteOffset"] = len(output_binary)
        output_document["bufferViews"][index]["byteLength"] = len(payload)
        output_binary.extend(payload)
    output_document["buffers"][0]["byteLength"] = len(output_binary)

    # Verify every non-image view and all geometry/rig/material JSON unchanged.
    for index, view in enumerate(document["bufferViews"]):
        if index in image_views:
            continue
        output_view = output_document["bufferViews"][index]
        start, output_start = view.get("byteOffset", 0), output_view["byteOffset"]
        assert binary[start:start + view["byteLength"]] == output_binary[output_start:output_start + output_view["byteLength"]]
    for key in document.keys() - {"bufferViews", "buffers"}:
        assert document[key] == output_document[key]

    encoded_json = json.dumps(output_document, separators=(",", ":"), ensure_ascii=False).encode()
    encoded_json += b" " * ((-len(encoded_json)) % 4)
    output_binary.extend(b"\0" * ((-len(output_binary)) % 4))
    output = (struct.pack("<III", 0x46546C67, 2, 28 + len(encoded_json) + len(output_binary))
              + struct.pack("<II", len(encoded_json), 0x4E4F534A) + encoded_json
              + struct.pack("<II", len(output_binary), 0x004E4942) + output_binary)
    OUTPUT.parent.mkdir(parents=True, exist_ok=True)
    OUTPUT.write_bytes(output)
    manifest = json.loads(MANIFEST.read_text())
    manifest["runtime_candidate"] = {
        "file": str(OUTPUT.relative_to(ROOT)), "bytes": len(output), "sha256": sha256(output),
        "source_sha256": sha256(source), "source_bytes": len(source),
        "producer": str(Path(__file__).relative_to(ROOT)),
        "method": "Only embedded PBR PNGs resized to at most 2048px with Pillow LANCZOS. No Blender geometry re-export, UV rebake or Meshy call.",
        "images": images, "byte_identical_nonimage_buffer_views": preserved,
        "unchanged_json_sections": sorted(document.keys() - {"bufferViews", "buffers"}),
        "acceptance": "Root approved bounded runtime integration; native import, gait, foot contact, controller feel and final author art remain open.",
        "additional_meshy_credits": 0,
    }
    MANIFEST.write_text(json.dumps(manifest, ensure_ascii=False, indent=2) + "\n")
    print(json.dumps(manifest["runtime_candidate"], ensure_ascii=False, indent=2))


if __name__ == "__main__":
    run()
