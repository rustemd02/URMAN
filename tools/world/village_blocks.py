"""Street and garden layout shared by the two plot exporters.

Run directly to republish just the street/lot layer over the live Studio plots.
Building transforms, address ownership, schedules and the Niva axis stay in
their source plots. Coordinates are metres in the connected world's X/Z plane.
"""
from __future__ import annotations

import json
from pathlib import Path


# Keep IDs used by the notebook and existing Street references. Tuck the
# turning points inside the main axes, not just at the edge of their snow.
# 'walk-' routes are public pedestrian cut-throughs, never driveable streets.
OPEN = {
    # Give the stop and H022 a full verge, then turn toward the lookout.
    "arrival-east": ("yana", 3.45, [(0, 12), (5, 12.52), (11, 12.88), (16, 12.85),
        (21, 12.45), (27, 11.9), (33, 11.68), (38, 11.95), (42, 12.5)]),
    "lane-36": ("chishma", 3.55, [(0, -36), (-6,-36), (-13,-35.85), (-21,-35.6),
        (-28,-35.9), (-35,-36.55), (-42,-36.8), (-49,-36.55), (-54,-36), (-57,-36)]),
    "cross-62-west": ("usal", 3.55, [(0,-62), (-6,-62), (-13,-62.25), (-21,-62.2),
        (-28,-61.8), (-36,-61.55), (-43,-61.85), (-50,-62.15), (-54,-62), (-57,-62)]),
    # End before the ravine fence. No drive through the cemetery to the south.
    "cross-62-east": ("usal", 3.35, [(0,-62), (6,-62), (13,-62.12), (20,-62),
        (26,-61.6), (32,-60.65), (37,-59.2), (41,-57.7)]),
    "cross84-west": ("bakcha", 3.75, [(0,84), (-6,84), (-13,83.5), (-21,83),
        (-28,83.25), (-35,83.95), (-42,84.5), (-48,84.65), (-54,84.3), (-57,84)]),
    "cross84-east": ("bakcha", 3.65, [(0,84), (6,84), (13,84.2), (21,84.5),
        (27,84.1), (33,83.65), (38,83.58), (42,84)]),
    "cross130-west": ("kyr", 3.55, [(0,130), (-6,130), (-13,130.3), (-21,130.75),
        (-27,131.15), (-35,132.15), (-43,132.35), (-49,131.75), (-54,130.9), (-57,130)]),
    "cross130-east": ("kyr", 3.5, [(0,130), (6,130), (13,130.12), (21,130.2),
        (28,129.9), (34,129.55), (39,129.9), (42,130.2)]),

    # A continuous western lane skirts the allotments, former sovkhoz office
    # and club. The little transverse lane behind the club reaches the square.
    "west-lane": ("chishma", 3.25, [(-57,-62), (-57.3,-50), (-57,-36), (-57.15,-22),
        (-56,-12), (-53.5,-1), (-52.25,11), (-52.6,25), (-52,34), (-50.8,46),
        (-51.4,54), (-54.5,59.1), (-56.5,60.9), (-57.1,64), (-57.2,74), (-57,84)]),
    "field-lane": ("kyr", 3.1, [(-57,84), (-57.3,96), (-57,107), (-56.8,120), (-57,130)]),
    "walk-club": ("urman", 1.65, [(-54.5,59.1), (-44,59.4), (-36,59.8), (-29.8,60), (-21.8,60)]),
    "walk-school": ("bakcha", 1.65, [(-29.8,60), (-29.95,66), (-29.9,75), (-28,83.25)]),
    # Behind the store there is room for a service lane along the east of
    # the mosque parcel. Join at the open ends, never through an entrance.
    "east-lane": ("yana", 2.8, [(0,31.25), (7,31.2), (14,31.25), (21,31.85), (25,32.43),
        (27,34), (27.8,40), (27,49), (23.2,56), (21.1,59), (20.88,64), (20.8,73), (21,84.5)]),
    "walk-arrival": ("yana", 1.7, [(21,12.45), (21,18), (20.8,26), (21,31.85)]),
    "walk-west-gardens": ("bakcha", 1.7, [(-21,83), (-21,94), (-21,107), (-20.85,119), (-21,130.75)]),
    "walk-east-gardens": ("bakcha", 1.7, [(21,84.5), (21,95), (21,107), (21.05,120), (21,130.2)]),
    "walk-apple-row": ("kyr", 1.6, [(-57,107), (-46,107.1), (-35,106.9), (-21,107)]),
    "walk-south-gardens": ("chishma", 1.7, [(-21,-35.6), (-21,-44), (-21.1,-54), (-21,-62.2)]),
}

FAR = {
    # All ends actually intersect the two existing winding axes. Never edit
    # yar-north here: its exact point order is also the passenger camera path.
    "yar-cross-1": ("yar", 3.5, [(69.5,-36), (77,-35.7), (85,-35.25), (92,-35.5), (102,-35.25), (110.5,-34)]),
    "yar-cross-2": ("yar", 3.5, [(77.5,34), (85,34.65), (94,37), (102,37.4), (111.6,36)]),
    "yar-cross-3": ("tau", 3.5, [(76.4,104), (83,103.6), (90,103.95), (97,104.25), (104,104.3), (111,104)]),
    "yar-tykryk": ("tau", 3.1, [(111.8,62), (118,62.2), (125,63), (131,64.4), (133.4,66.5)]),
    "yar-forestry": ("yar", 3.5, [(76,120), (81,123.5), (87,124.8), (94,125.3),
        (101,124.9), (107,122), (110,117), (111,110), (111,104)]),
    "yar-high-lane": ("tau", 3.1, [(133.4,66.5), (133.8,73), (133.65,83), (133.4,92),
        (129.5,98), (124.5,101.7), (118,103.5), (111,104)]),
    "yar-dairy": ("tuben", 3.4, [(77,-84), (84,-83.3), (93,-83.6), (101,-83.8),
        (107.5,-82.4), (111.6,-78), (112.4,-72), (112,-66)]),
    "yar-lower": ("tuben", 4.2, [(75.65,-62), (83,-62.8), (92,-64.25), (98,-64.6), (106,-65.35), (112,-66)]),
    "walk-well": ("yar", 1.6, [(67.6,-33.5), (70.8,-31), (72.15,-27), (71.7,-23), (68.95,-18.5)]),
    "walk-bakery": ("yar", 1.7, [(70.8,-31), (76,-29), (81,-29.3), (85,-31), (85,-35.25)]),
}


def publish(doc, axes):
    by_id = {r["id"]: r for r in doc["roads"]}
    for key, (street, width, points) in axes.items():
        by_id[key] = dict(id=key, street=street, points=[list(p) for p in points], width=width)
    doc["roads"] = list(by_id.values())
    # Move the height sample with its frontage. A new lane behind the house
    # must never take ownership of the pad or shift the building itself.
    for entity in doc["entities"]:
        pad = entity["params"].get("terrainPad")
        if not pad:
            continue
        x, z = pad["streetAnchor"]
        if axes is OPEN:
            if x == 0:
                continue
            frontage = ("lane-36", "arrival-east", "cross-62-west", "cross84-west",
                        "cross84-east", "cross130-west", "cross130-east")
        else:
            house = entity["id"].split("/")[-1]
            frontage = {"h078-house": ("yar-cross-2",), "ns-m-w3-house": ("yar-cross-3",)}.get(house, ())
        for key in frontage:
            points = by_id[key]["points"]
            for (ax, az), (bx, bz) in zip(points, points[1:]):
                if min(ax, bx) <= x <= max(ax, bx) and ax != bx:
                    road_z = az + (bz - az) * (x - ax) / (bx - ax)
                    if abs(road_z - z) < 3:
                        pad["streetAnchor"][1] = round(road_z, 3)


def rebuild_open(doc):
    publish(doc, OPEN)
    doc["note"] = "Уличные кварталы от Усал до Кыр. Подходы к площади, проходы между садами и западный объезд. Генератор tools/world/village_blocks.py."
    # Re-cut only the gardens. A frontage, house transform, address plate,
    # parked vehicle or gate cannot change as a side effect of a back lane.
    gardens = ["005","006","010","011","013","014","016","017","026","029","043"]
    blocks = {f"ADR-H{key}" for key in gardens}
    for lot in doc["lots"]:
        if lot["id"] in blocks:
            side = 1 if lot["position"][0] > 0 else -1
            depth = 14.8 if lot["id"] in {"ADR-H014", "ADR-H016"} else 15.1
            lot["position"][0] = side * (4 + depth / 2)
            lot["size"][1] = depth
        if lot["id"] in {"ADR-H008", "ADR-H044", "ADR-H045"}:
            lot["position"][1], lot["size"][1] = 96.1, 16.2
        if lot["id"] in {"ADR-H001", "ADR-H003", "ADR-H004"}:
            lot["position"][1], lot["size"][1] = 117.9, 16.2


def rebuild_far(doc):
    publish(doc, FAR)
    doc["note"] = "Заречье. Подъезды к лесничеству и молокозаводу, верхняя улица и пешеходная связь от колодца к пекарне. Генератор tools/world/village_blocks.py."


if __name__ == "__main__":
    world = Path(__file__).resolve().parents[2] / "game/content/world"
    for filename, rebuild in (("open_part", rebuild_open), ("far_bank", rebuild_far)):
        path = world / f"act1_{filename}.world.v1.json"
        plot = json.loads(path.read_text(encoding="utf-8"))
        rebuild(plot)
        path.write_text(json.dumps(plot, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
