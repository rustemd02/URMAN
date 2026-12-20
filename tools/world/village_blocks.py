"""Street and garden layout shared by the two plot exporters.

Run directly to republish just the street/lot layer over the live Studio plots.
Building transforms, address ownership, schedules and the Niva axis stay in
their source plots. Coordinates are metres in the connected world's X/Z plane.
"""
from __future__ import annotations

import json
import math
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
        (-56,-12), (-54.35,-5), (-53.5,-1), (-52.22,4.7), (-52.25,11), (-52.6,25), (-52,34), (-50.8,46),
        (-51.4,54), (-54.5,59.1), (-56.5,60.9), (-57.1,64), (-57.2,74), (-57,84)]),
    "field-lane": ("kyr", 3.1, [(-57,84), (-57.8,90), (-58.45,96), (-57.95,101), (-57,107), (-56.65,114), (-57.55,122), (-57,130)]),
    "walk-club": ("urman", 1.65, [(-54.5,59.1), (-44,59.4), (-36,59.8), (-29.8,60), (-21.8,60)]),
    "walk-school": ("bakcha", 1.65, [(-29.8,60), (-29.95,66), (-29.9,75), (-28,83.25)]),
    # Two cars can pass between Tukay and the market aisle. Beyond the
    # lookout junction the lane narrows along the mosque and the gardens.
    "east-lane-market": ("yana", 4.4, [(0,30.66), (7,30.66), (14,30.66), (21,30.82), (25,31.55), (27,34)]),
    "east-lane": ("yana", 2.8, [(27,34), (27.8,40), (27,49), (23.2,56),
        (21.1,59), (20.88,64), (20.8,73), (21,84.5)]),
    # Back in from Tukay and unload beside the shop, short of the mosque garden.
    "milash-delivery": ("tukay", 2.5, [(0,45.15), (11.4,45.15)]),
    "walk-arrival": ("yana", 1.7, [(21,12.45), (21,18), (20.8,26), (21,30.82)]),
    "walk-west-gardens": ("bakcha", 1.7, [(-21,83), (-20.62,91), (-20.91,98), (-21,107), (-21.22,114), (-20.85,119), (-21,130.75)]),
    "walk-east-gardens": ("bakcha", 1.7, [(21,84.5), (21.15,92), (20.88,99), (21,107), (21.24,114), (21.05,120), (21,130.2)]),
    "walk-apple-row": ("kyr", 1.6, [(-57,107), (-50,107.34), (-44,107.16), (-36,106.85), (-29,106.52), (-21,107)]),
    "walk-south-gardens": ("chishma", 1.7, [(-21,-35.6), (-21,-44), (-21.1,-54), (-21,-62.2)]),
    # A pedestrian alley follows the rear of the gardens and reaches the main
    # street in the gap between the family yard and the next row of fences.
    "walk-bath-lane": ("chishma", 1.32, [(-56,-12),(-51.5,-11.8),(-44,-11.65),
        (-37,-12.1),(-30,-12.35),(-24,-12.48),(-21.7,-12.94),(-13,-12.94),(-5,-12.96),(-.6,-13.5)]),
    # North field circuit. The grain lorry turns outside the last gardens.
    # No road is driven along the narrowing ledge above the ravine.
    "hay-loop": ("kyr", 3.2, [(0,150),(1.2,153),(5,155.55),(12,156.1),(20,156.95),
        (28,156.7),(34,155.95),(38.4,153.6),(40.1,149),(40.4,142),(41,135),(42,130.2)]),
    "walk-hayfields": ("kyr", 1.65, [(-57,130),(-53.8,137.5),(-47,143.5),(-38,148),
        (-30,152.6),(-24.4,154.6),(-16,154),(-8.5,153.15),(-4.3,152.8),(0,150)]),
    "walk-lookout": ("yana", 1.55, [(42,12.5),(44.6,12.65),(45.68,15.45),(44.93,19.5),(44.67,25.9),
        (44.56,29.8),(43.48,31.48),(41.1,32.4),(36.5,33.6),(31.6,33.15),(27,34)]),
    # A foot connection to the north side of the school grounds and the shop
    # frontage. Neither axis cuts through a yard to shorten a route.
    "walk-school-east": ("bakcha", 1.6, [(-5.5,60),(-4.25,64.4),(-4.1,72.7),
        (-4.65,79.8),(-6,84)]),
    "walk-willow": ("bakcha", 1.38, [(42,84),(44.1,85.6),(44.92,88.6),
        (44.7,93.1),(44.56,96.9),(44.55,101.4),(44.61,105.5)]),
}

FAR = {
    # The passenger camera consumes this exact yar-north station sequence.
    "yar-north": ("yar", 4.2, [(62,-25),(72,-16),(76,4),(77.5,34),(75.5,62),(77,92),(76,120)]),
    "yar-east": ("tau", 4.2, [(112,-66),(110,-30),(113,6),(111,44),(113,80),(111,104)]),
    "yar-south": ("yar", 4.2, [(62,-25),(75,-44),(77,-84)]),
    "yar-cross-1": ("yar", 3.5, [(69.52632,-36), (77,-35.7), (85,-35.25), (92,-35.5), (102,-35.25), (110.22222,-34)]),
    "yar-cross-2": ("yar", 3.5, [(77.5,34), (85,34.65), (94,37), (102,37.4), (111.42105,36)]),
    "yar-cross-3": ("tau", 3.5, [(76.57143,104), (83,103.6), (90,103.95), (97,104.25), (104,104.3), (111,104)]),
    "yar-tykryk": ("tau", 3.1, [(112,62), (118,62.45), (122,63.1), (125,63.45), (131,64.4), (133.4,66.5)]),
    "yar-forestry": ("yar", 3.5, [(76,120), (81,123.5), (87,124.8), (94,125.3),
        (101,124.9), (107,122), (110,117), (111,110), (111,104)]),
    "yar-high-lane": ("tau", 3.1, [(133.4,66.5), (133.8,73), (133.65,83), (133.4,92),
        (129.5,98), (124.5,101.7), (118,103.5), (111,104)]),
    "yar-dairy": ("tuben", 3.4, [(77,-84), (84,-83.3), (93,-83.6), (101,-83.8),
        (107.5,-82.4), (111.6,-78), (112.4,-72), (112,-66)]),
    "yar-lower": ("tuben", 4.2, [(75.9,-62), (83,-62.8), (92,-64.25), (98,-64.6), (106,-65.35), (112,-66)]),
    "walk-well": ("yar", 1.6, [(67.6,-33.5), (70.8,-31), (72.15,-27), (71.7,-23), (68.95,-18.5)]),
    "walk-bakery": ("yar", 1.7, [(70.8,-31), (76,-29), (81,-29.3), (85,-31), (85,-35.25)]),
    # The upper row needs a rear service route for deliveries. Its south end
    # comes off the creamery road; the north end shares the uphill turning.
    "hill-service": ("tau", 2.95, [(112,-66),(118,-66.35),(125,-65.8),(130,-64.7),
        (133,-61.2),(134.1,-54.5),(133.95,-42),(133.2,-28),(134.2,-15),(135.2,-2),
        (135.6,9),(135.1,19),(134.2,31),(133.7,45),(134.25,56),(133.4,66.5)]),
    "walk-river-meadow": ("yar", 1.65, [(77,92),(73.3,96),(68,97.3),(62,99.55),
        (59,103.3),(58.7,108),(61,112.8),(66.5,115.75),(72,117),(76,120)]),
    "walk-high-gardens": ("tau", 1.5, [(77,92),(81,95.3),(88,95.7),(92.3,95.95),
        (93.2,99.6),(94,104.12)]),
    "walk-creamery": ("tuben", 1.8, [(77,-84),(80.5,-78.2),(82.9,-72.6),(86,-68),
        (88.25,-65.9),(92,-64.25)]),
    "walk-bread-run": ("yar", 1.65, [(75,-44),(79.5,-46.8),(82,-50.5),(85.5,-52.25),
        (88,-52.25),(91.5,-51.8),(92,-55.9),(92,-64.25)]),
}


def publish(doc, axes):
    by_id = {r["id"]: r for r in doc["roads"]}
    if len(by_id) != len(doc["roads"]):
        raise ValueError(f"{doc['id']}: duplicate road id")
    for key, (street, width, points) in axes.items():
        if width <= 0 or len(points) < 2 or any(math.dist(a, b) < .01 for a, b in zip(points, points[1:])):
            raise ValueError(f"{key}: invalid road profile")
        # Preserve Studio annotations and any additional hand-authored roads.
        by_id.setdefault(key, {}).update(id=key, street=street, points=[list(p) for p in points], width=width)
    doc["roads"] = list(by_id.values())
    # Project onto the frontage the surveyor selected. A new lane behind
    # the house cannot capture its level, even on a bend. Studio owns building
    # transforms and authored anchors on the main road, FAP and bridge axes.
    for entity in doc["entities"]:
        params = entity["params"]
        pad = params.get("terrainPad")
        if not pad or "address" not in params:
            continue
        x, z = pad["streetAnchor"]
        best = 2.5
        landing = None
        for road in doc["roads"]:
            if road["street"] != params["address"]["street"] or road["id"].startswith("walk-"):
                continue
            for (ax, az), (bx, bz) in zip(road["points"], road["points"][1:]):
                dx, dz = bx-ax, bz-az
                span = dx*dx + dz*dz
                if span < .0001:
                    raise ValueError(f"{road['id']}: coincident road stations")
                t = max(0, min(1, ((x-ax)*dx + (z-az)*dz)/span))
                px, pz = ax+t*dx, az+t*dz
                distance = math.hypot(x-px, z-pz)
                if distance < best:
                    best, landing = distance, [round(px, 3), round(pz, 3)]
        if landing is not None and best > .001:
            pad["streetAnchor"] = landing


# Rows are surveyed from one end of a block to the other. Each station is
# (street X, street Z, garden X, garden Z). Both neighbours use *the same*
# division, even at a bend. Order here is geographical, not house numbering.
OPEN_ROWS = [
    # Gardens on Усал back onto Чишмә across a clear verge. The southern strip
    # terminates at the footpath between these gardens and Тукай.
    ("H041 H025 H027", [(-54,-58.25,-53.6,-39.55), (-43.4,-58.05,-43.4,-39.8),
                        (-33.1,-58.1,-33.1,-39.55), (-22.65,-58.45,-22.65,-38.95)]),
    ("H021 H073 H024", [(-53.6,-32.55,-53.1,-14), (-43.4,-33.05,-43.4,-13.6),
                        (-33.1,-32.65,-33.1,-14), (-22.65,-32.1,-22.65,-14)]),
    ("NS-M-E1", [(-54,-65.8,-53.9,-85), (-40.1,-65.2,-39.4,-83.3)]),
    ("H029 H026", [(-4,-58.8,-19.35,-58.85), (-4.2,-48.75,-19.45,-48.75),
                   (-4,-38.65,-19.25,-38.6)]),
    ("H046", [(-4.75,-32.95,-22.65,-32.1), (-4,-14,-22.65,-14)]),
    # Tamara's quest owns the entire middle boundary, retained as a keep.
    ("H030 H023 H028", [(4,-58.9,22.35,-59), (4,-48.085,22.35,-48.085),
                        (4,-37.415,22.35,-37.415), (3.65,-26.765,22.35,-26.765)]),
    # Approach to the bridge. The rear division between the two side
    # streets continues right across the block to the ravine.
    ("H032 H049", [(4,-21.22,22.35,-21.22), (3.85,-11.1,22.35,-11.1), (4,-1,22.35,-1)]),
    ("H047 H031", [(22.35,-21.22,22.35,-6.8), (33,-20.65,32.875,-6.8), (43,-20.5,43,-6.8)]),
    ("H036 H037", [(22.35,8.65,22.35,-6.8), (32.75,8.35,32.875,-6.8), (43,8.8,43,-6.8)]),
    ("H022", [(5.65,9.95,5.65,-1), (17.35,10.15,17.35,-1)]),
    ("H035 H038", [(22.65,15.95,22.65,28.4), (32.75,15.35,32.75,30.5), (43,16.05,43,29.8)]),
    # BabaiRelocation.DoorZ - YardSideMin. The existing quest fence owns it.
    ("H018", [(-4.55,12.31685,-20,12.31685), (-4.55,23.45,-20,23.65)]),
    ("H017", [(4.1,15.4,19.35,15.4), (4.1,28.05,19.35,28.05)]),
    # Shop roof ends at x=14.96. Keep the 55 cm inset by the office plinth.
    ("H020", [(5,33.8,15.65,33.8), (5,43.25,15.65,43.25)]),
    # Beyond the square. A service lane and a footpath skirt the gardens.
    ("H016 H014", [(4.1,60.25,18.75,60.25), (4,70.55,18.75,70.55), (4,81.35,18.75,81.45)]),
    ("H012 H042", [(-54.1,80.8,-53.85,62.2), (-43,81,-43,61.8), (-31.95,79.7,-32.1,61.9)]),
    # H019 eaves end at 32.92, H015 shed starts at 33.164 after the
    # runtime dwelling scale correction. The post must fit between them.
    ("H019 H015", [(22.85,80.6,22.85,61.7), (33.04,80,33.04,61), (43,80.35,43.2,62)]),
    ("H010 H006 H005", [(-4,87.1,-19.45,87), (-4,100.55,-19.45,100.55),
                        (-4,113.95,-19.35,113.95), (-4,127,-19.35,127.6)]),
    ("H013 H011 H043", [(4,87.4,19.35,87.65), (4,100.55,19.35,100.55),
                        (4,113.95,19.45,113.95), (4,127.15,19.45,127.2)]),
    ("H045 H044 H008", [(-54,88.4,-53.55,105.45), (-43.4,88.25,-43.4,105.4),
                        (-33.1,87.55,-33.1,105.3), (-22.55,86.9,-22.55,105.4)]),
    ("H004 H001 H003", [(-54,127.35,-54.1,108.65), (-43.4,128.45,-43.4,108.7),
                        (-33.1,128.3,-33.1,108.5), (-22.55,127.15,-22.55,108.6)]),
    ("H009 H040", [(22.55,88.15,22.55,107.5), (32.75,87.25,32.75,107), (43,87.7,43.35,106.4)]),
    ("H007 H002", [(22.55,126.4,22.55,107.5), (32.75,125.85,32.75,107), (43,126.65,43.35,106.4)]),
    ("NS-M-W1", [(-4,133.65,-23,134.25), (-4,150,-23.55,151)]),
    ("NS-E-N1", [(4,133.65,22.55,134), (4,150,22.55,153)]),
    ("NS-E-S1", [(22.55,134,22.55,153), (34,133.4,35,152.4)]),
]

FAR_ROWS = [
    # River gardens. A single spine follows the river bend, instead of
    # gaps and overlapping rectangles at every change of road tangent.
    ("NS-M-E5 H033 H034", [(73.35,-84.7,58.4,-85.7), (72.8,-73.23,57.7,-74),
                           (72.25,-62.58,57.1,-63.35), (71.55,-51.4,56.9,-51.95)]),
    ("H048 H039 H069 H074 H076 H080 NS-W-N2", [
        (68.3,-14,54.45,-11.2), (72.35,5.25,57.15,7.3), (73.05,20.4,57.55,21.2),
        (74,35.35,58.35,35), (72.8,48.95,57.6,47.85), (71.85,62,56.65,61.65),
        (72.6,77.15,57.3,77.95), (73.4,92.9,58,93.65)]),
    # Plots in the narrow central block meet along straight back lines.
    ("H071 H072", [(79.65,3.8,94.45,3.15), (80.4,18,94.45,17.4), (81.05,32,94.85,31.25)]),
    ("H075 H077 H081 NS-W-N1", [(80.85,39.6,95.3,40.5), (79.95,51.25,95.3,52.3),
                              (79.25,63.15,95.3,63.3), (80,78.05,95.3,77.25), (80.6,92.5,95.3,91.65)]),
    ("NS-N-E3 H070", [(108,-60.45,94,-61.1), (107.4,-49,94.14,-49.8),
                      (106.8,-37.8,94.4,-38.75)]),
    ("H050 H082 H079", [(106.4,-30.1,91.6,-28.9), (107.35,-17.65,92.45,-16.4),
                        (108.35,-5.85,94.45,-4.65), (109.35,6.65,94.45,7.8)]),
    ("H078", [(95.3,40.5,95.3,56.45), (107.45,39.95,108.65,55.25)]),
    ("NS-N-E1", [(108.75,67.95,95.3,68.65), (109.35,80.5,95.3,81.4)]),
    ("NS-M-W3", [(95.3,100.45,95.3,85.15), (108.55,100.55,109.2,85.15)]),
    # Uphill station lines fan out very slightly to absorb both bends.
    ("NS-M-W5 NS-M-E4B NS-M-W4B NS-N-E2B NS-M-E4 NS-M-W4 NS-N-E2 H083 NS-M-E3B", [
        (115.3,-60.35,130.3,-59.6), (114.45,-44.85,129.35,-43.95), (113.7,-28.7,128.85,-29.1),
        (114.8,-16.6,129.9,-17.85), (115.7,-5.65,130.85,-6.95), (116.6,5.95,131.65,5.7),
        (116,18.95,131.2,19.7), (115.3,31.45,130.55,32.2), (114.7,45,129.75,45),
        (115.55,59.7,130.4,59.15)]),
    ("NS-N-E1B NS-M-E3", [(116.05,68.6,130.9,67.8), (116.65,80,131.25,80.2),
                         (115.6,93,129.45,93.65)]),
]


def lay_out_yards(doc, rows):
    lots = {lot["id"][4:]: lot for lot in doc["lots"]}
    houses = {p["address"]["id"][4:]: p for e in doc["entities"]
              if "address" in (p := e["params"])}
    for names, stations in rows:
        names = names.split()
        if len(stations) != len(names) + 1:
            raise ValueError(f"Bad yard divisions for {names}")
        for key, start, end in zip(names, stations, stations[1:]):
            lot = lots.pop(key)
            a, b = start[:2], end[:2]
            c, d = end[2:], start[2:]
            # Local +Z points into the street. Normalise winding once for all
            # consumers, including the snow and vehicle frontage rectangle.
            if (b[0]-a[0])*(d[1]-a[1]) > (b[1]-a[1])*(d[0]-a[0]):
                a, b, c, d = b, a, d, c
            corners = [a, b, c, d]
            for i, (x, z) in enumerate(corners):
                px, pz = corners[i-1]
                nx, nz = corners[(i+1) % 4]
                if (x-px)*(nz-z) >= (z-pz)*(nx-x):
                    raise ValueError(f"{key}: crossed or concave yard boundary")
            lot["corners"] = list(map(list, corners))
            width = math.dist(a, b)
            sx, sz = (b[0]-a[0])/width, (b[1]-a[1])/width
            depth = max((x-a[0])*sz - (z-a[1])*sx for x,z in (c,d))
            lot["position"] = [round((a[0]+b[0]+depth*sz)/2, 4), round((a[1]+b[1]-depth*sx)/2, 4)]
            lot["size"] = [round(width, 4), round(depth, 4)]
            lot["yawDegrees"] = round(math.degrees(math.atan2(-sz, sx)), 4)
            if lot["kind"] != "parcel":
                lot.pop("gatePoint", None)
                continue  # kit and quest entrances are resolved on the actual scene
            house = houses[key]
            # Gate-post midpoints in urman_village_exterior_kit.glb, relative
            # to each catalogue origin. Project the approach onto the new line.
            variant = house["catalogId"].split("villageparcel-variant")[1][0]
            offset = {"a": 1.92, "b": 3.02, "c": 3.27}[variant] * house["scale"]
            yaw = math.radians(house["yawDegrees"])
            x, _, z = house["position"]
            u, v = math.cos(yaw), -math.sin(yaw)
            alignment = sx*u + sz*v
            if alignment <= 0 or width < 5.22:
                raise ValueError(f"{key}: gate cannot face its street")
            t = ((x-a[0])*u + (z-a[1])*v + offset) / alignment
            t = max(2.61, min(width-2.61, t))
            lot["gatePoint"] = [round(a[0]+sx*t, 4), round(a[1]+sz*t, 4)]
    if lots:
        raise ValueError(f"Unassigned yards {sorted(lots)}")


def rebuild_open(doc):
    publish(doc, OPEN)
    doc["note"] = "От Усал до Кыр. Объезд через сенокос, проходы к школе и садам, выходы к берегу. Генератор tools/world/village_blocks.py."
    lay_out_yards(doc, OPEN_ROWS)


def rebuild_far(doc):
    publish(doc, FAR)
    lay_out_yards(doc, FAR_ROWS)
    doc["note"] = "Заречье. Хозяйственный проезд за верхней улицей, луга у лесничества и тропы к пекарне и молокозаводу. Генератор tools/world/village_blocks.py."


if __name__ == "__main__":
    world = Path(__file__).resolve().parents[2] / "game/content/world"
    # Prepare the pair before publishing either district. A bad boundary or
    # missing parcel on bank two must not leave the first one half-updated.
    pending = {}
    for filename, rebuild in (("open_part", rebuild_open), ("far_bank", rebuild_far)):
        path = world / f"act1_{filename}.world.v1.json"
        plot = json.loads(path.read_text(encoding="utf-8"))
        rebuild(plot)
        pending[path] = json.dumps(plot, ensure_ascii=False, indent=2, allow_nan=False) + "\n"
    for path, data in pending.items():
        if path.read_text(encoding="utf-8") != data:
            path.write_text(data, encoding="utf-8")
