"""Blender 4.5: measured exterior joinery for Mansur and Gulsina's home.

Run blender --background --factory-startup --python tools/world/build_babai_joinery.py
The house survey is in Godot metres (+Z faces the yard). The GLB is split by
finish, snow and moving parts, not by board. The game supplies its own seasonal
materials and simple contacts. Preserve the origin when re-exporting.
"""
from collections import defaultdict
from pathlib import Path
from math import atan2, cos, sin, sqrt, pi, tau
import ast
import operator
import re

import bpy
import bmesh
from mathutils import Vector as V

ROOT = Path(__file__).resolve().parents[2]
SCRIPTS = ROOT / "game/scripts"
OUTPUT = ROOT / "game/assets/generated/babai_joinery.glb"


def survey():
    """The same dimensional expressions used by the walkable shell."""
    ops = {ast.Add: operator.add, ast.Sub: operator.sub, ast.Mult: operator.mul, ast.Div: operator.truediv}
    values = {}

    def number(node):
        if isinstance(node, ast.Constant):
            return float(node.value)
        if isinstance(node, ast.Name):
            return values[node.id]
        if isinstance(node, ast.UnaryOp) and isinstance(node.op, ast.USub):
            return -number(node.operand)
        return ops[type(node.op)](number(node.left), number(node.right))

    plan = (SCRIPTS / "BabaiHousePlan.cs").read_text()
    for name, expr in re.findall(r"public const (?:float|int) (\w+) = ([^;]+);", plan):
        values[name] = number(ast.parse(re.sub(r"(?<=\d)f\b", "", expr), mode="eval").body)
    inside = (SCRIPTS / "StyleBenchmarkInteriorFactory.cs").read_text()
    values["DoorX"] = float(re.search(r"float DoorX = ([-.\d]+)f", inside)[1])
    values["FlueZ"] = float(re.search(r"Vector3 StoveAnchor = new\([^,]+,[^,]+, ([-.\d]+)f", inside)[1])
    return values


D = survey()
CX, CZ = D["CentreX"], D["CentreZ"]
WEST, EAST, FRONT, BACK = D["WallWest"], D["WallEast"], D["WallFront"], D["WallBack"]
DOOR = D["DoorX"]
SLOPE = (D["Ridge"] - D["Eave"]) / (.5 * D["Width"])
KNEE, EDGE, DRIP = D["RoofHalfRun"], D["RoofEdge"], D["RoofDrip"]
DEPTH = D["Depth"] + 1.30
X, Y, Z = V((1, 0, 0)), V((0, 1, 0)), V((0, 0, 1))
FINISH = {
    "Larch": "7e573b", "DarkOak": "51382a", "Cedar": "aa8054",
    "Ivory": "e1d8bd", "Juniper": "416967", "Sage": "85a69a",
    "Metal": "596568", "Tin": "818783", "Iron": "3d3833",
    "Lime": "bcaa8f", "Lamp": "ffdfa4", "Snow": "dce4ea",
    "Yarn": "774a42", "Rib": "63464b", "Patch": "b13b3d",
}
parts = defaultdict(lambda: ([], []))


def prism(role, outline, depth):
    """Extrude a real, possibly scalloped board rather than a cutout texture."""
    verts, faces = parts[role]
    base = len(verts)
    n = len(outline)
    for offset in (-.5, .5):
        verts.extend(V(v) + depth * offset for v in outline)
    faces.append([base + i for i in reversed(range(n))])
    faces.append([base + n + i for i in range(n)])
    for i in range(n):
        a, b = base + i, base + (i + 1) % n
        faces.append((a, b, b + n, a + n))


def plank(role, at, size, angle=0):
    x, y, z = size
    u, v = V((cos(angle), sin(angle), 0)) * (x / 2), V((-sin(angle), cos(angle), 0)) * (y / 2)
    p = V(at)
    prism(role, [p - u - v, p + u - v, p + u + v, p - u + v], Z * z)


def girder(role, a, b, width, depth):
    mid, vec = (V(a) + V(b)) / 2, V(b) - V(a)
    plank(role, mid, (vec.length, width, depth), atan2(vec.y, vec.x))


def spindle(role, at, axis, profile, count=12, flatten=1):
    """Radius and signed length along the shaft. End faces are capped."""
    verts, faces = parts[role]
    base = len(verts)
    direction = V(axis).normalized()
    u = (X if abs(direction.x) < .95 else Z).cross(direction).normalized()
    v = direction.cross(u).normalized()
    for r, h in profile:
        for i in range(count):
            angle = tau * i / count
            verts.append(V(at) + direction * h + r * (u * (flatten * cos(angle)) + v * sin(angle)))
    for j in range(len(profile) - 1):
        for i in range(count):
            a = base + j * count + i
            b = base + j * count + (i + 1) % count
            faces.append((a, b, b + count, a + count))
    faces.append(list(reversed(range(base, base + count))))
    faces.append(list(range(len(verts) - count, len(verts))))


def rod(role, a, b, radius, sides=10):
    vec = V(b) - V(a)
    spindle(role, a, vec, [(radius, 0), (radius, vec.length)], sides)


def fret(role, start, end, deep, repeats, thickness):
    """Saw a shallow scallop and an open diamond through each repeat."""
    a, d = V(start), V(end) - V(start)
    step = d / repeats
    down = V((step.y, -step.x, 0)).normalized() * deep
    for i in range(repeats):
        def p(s, t):
            return a + (i + s) * step + down * t

        pts = [p(0, 0), p(1, 0), p(1, .63), p(.84, .66), p(.72, .79),
               p(.62, .83), p(.5, 1), p(.38, .83), p(.28, .79), p(.16, .66), p(0, .63)]
        top, right, bottom, left = p(.5, .14), p(.70, .41), p(.5, .68), p(.30, .41)
        for line in ([pts[0], pts[1], right, top, left],
                     [pts[1], *pts[2:7], bottom, right],
                     [*pts[6:], pts[0], left, bottom]):
            prism(role, line, Z * thickness)


def mansard():
    for side in (-1, 1):
        knee = V((CX + KNEE * side, D["RoofKnee"], CZ))
        edge = V((CX + EDGE * side, DRIP, CZ))
        along = (edge - knee).normalized()
        normal = V((-along.y * side, along.x * side, 0))
        length = (edge - knee).length
        angle = atan2(along.y, along.x)
        mid = (edge + knee) / 2
        # The lower metal skin continues over the boarded knee. The folded
        # cover starts under the upper seam. No empty triangle at either end.
        plank("Shell_Metal", mid + normal * .045, (length + .10, .09, DEPTH), angle)
        plank("Shell_Tin", knee + normal * .085 + Y * .063, (.16, .178, DEPTH + .012), angle)
        plank("Winter_Snow", mid + normal * .117, (length + .03, .054, DEPTH), angle)
        for i in range(1, 22):
            p = mid + normal * .107 + Z * (DEPTH * (i / 22 - .5))
            plank("Shell_Metal", p, (length + .07, .034, .020), angle)
        for end in (-1, 1):
            w = CX + side * (KNEE - .03)
            z = CZ + end * (DEPTH / 2 - .5)
            prism("Shell_Juniper", [(w, DRIP, z), (w, knee.y, z), (edge.x, DRIP, z)], Z * .085)
            pos = mid + Z * end * (DEPTH / 2 - .025)
            plank("Shell_Ivory", pos, (length + .14, .14, .11), angle)
            plank("Shell_Juniper", pos + Z * end * .064, (length + .085, .043, .024), angle)
        plank("Shell_DarkOak", ((edge.x + knee.x) / 2, DRIP + .032, CZ),
              (EDGE - KNEE + .08, .069, DEPTH - .04))
        plank("Shell_Ivory", edge + Y * .01, (.085, .15, DEPTH))
        plank("Shell_Tin", edge + normal * .103 - Y * .045, (.036, .107, DEPTH))

        # Rolled zinc gutter, straps and a swan neck ending over the splash strip.
        x, y = edge.x + side * .139, DRIP - .154
        for i in range(6):
            a = -pi + (i + .5) * pi / 6
            plank("Shell_Tin", (x + .085 * cos(a), y + .085 * sin(a), CZ),
                  (.0465, .007, DEPTH), a + pi / 2)
        for dx in (-.084, .084):
            rod("Shell_Tin", (x + dx, y, CZ - DEPTH/2), (x + dx, y, CZ + DEPTH/2), .008, 8)
        for i in range(10):
            at = BACK + .17 + i*1.21
            plank("Shell_Iron", (x - side*.082, y - .09, at), (.28, .025, .036))
            plank("Shell_Iron", (edge.x, y + .003, at), (.029, .21, .036))
        z, drain = BACK + .55, (WEST if side < 0 else EAST) + side * .27
        # Keep the inclined branch above the nearest window.
        path = [(x, y-.054, z), (x, y-.26, z), (drain, y-.77, z),
                (drain, .4, z), (drain+side*.23, .20, z)]
        for a, b in zip(path, path[1:]):
            rod("Shell_Tin", a, b, .053)
            rod("Shell_Tin", a, V(a) + (V(b)-V(a)).normalized() * .082, .060)
        for h in (.53, D["Storey"], y-.89):
            plank("Shell_Iron", (drain - side * .081, h, z), (.16, .026, .035))
            rod("Shell_Iron", (drain, h-.019, z), (drain, h+.019, z), .062)

def trim():
    for side in (-1, 1):
        # The lower log ends stay exposed. The newer weatherboard wall has
        # corner stiles and a short splayed return on the gable face.
        x = WEST if side < 0 else EAST
        for sign, wall in ((1, FRONT), (-1, BACK)):
            z = wall + sign * .159
            plank("Shell_Juniper", (x - side*.045, 4.18, z), (.30, 2.67, .058))
            plank("Shell_Ivory", (x - side*.15, 4.18, z + sign*.036), (.036, 2.66, .024))
            plank("Shell_Juniper", (x + side*.16, 4.18, wall - sign*.034), (.055, 2.68, .28))
            plank("Shell_Ivory", (x + side*.195, 4.18, wall - sign*.14), (.022, 2.68, .025))
        plank("Shell_DarkOak", (x + side*.15, 2.78, CZ), (.045, .18, D["Depth"]-.18))
        plank("Shell_Ivory", (x + side*.176, 2.873, CZ), (.077, .042, D["Depth"]-.10))
        for i in range(10):
            # Real outriggers above the windows, bearing the low skirt.
            z = BACK + .17 + i*1.21
            plank("Shell_Juniper", (x + side*.464, 5.432, z), (.70, .092, .082))
            girder("Shell_Juniper", (x + side*.136, 5.28, z), (x + side*.45, 5.426, z), .062, .046)
    for sign, wall in ((1, FRONT), (-1, BACK)):
        # Interrupt the string course behind the canopy. Its roof flashing
        # takes the water there. No stripe crosses the entry truss.
        for lo, hi in ([(WEST+.14, DOOR-1.11), (DOOR+1.11, EAST-.14)]
                       if sign > 0 else [(WEST+.14, EAST-.14)]):
            for name, h, at, width, offset in (("DarkOak", .15, 2.79, .062, .16),
                                               ("Sage", .043, 2.72, .077, .192),
                                               ("Ivory", .044, 2.886, .107, .177)):
                plank("Shell_"+name, ((lo+hi)/2, at, wall+sign*offset), (hi-lo, h, width))
        # A slim pent roof divides the inhabited loft from the weatherboard
        # storey. Its rim sits above both the trim and the moving top sashes.
        span = D["Width"] + .55
        plank("Shell_Juniper", (CX, 5.56, wall + sign*.17), (span, .192, .077))
        plank("Shell_Ivory", (CX, 5.506, wall + sign*.234), (span+.09, .052, .134))
        prism("Shell_Metal", [(CX, y, wall+sign*z) for y,z in
             ((5.69,.13),(5.583,.425),(5.55,.425),(5.657,.13))], X * span)
        plank("Shell_Tin", (CX, 5.542, wall + sign*.423), (span, .066, .017))
        # Upper verge undercut: restrained front fretwork, plain rear.
        for side in (-1, 1):
            a = V((CX, D["Ridge"]-.061, wall + sign*.517))
            b = V((CX + KNEE*side, D["RoofKnee"]-.061, a.z))
            girder("Shell_Juniper", a, b, .142, .10)
            girder("Shell_Ivory", a-Y*.046+Z*sign*.055, b-Y*.046+Z*sign*.055, .029, .028)
            if sign > 0:
                start, end = sorted([a, b], key=lambda v: v.x)
                fret("Detail_Ivory", start-Y*.107, end-Y*.107, .135, 27, .034)

    # A recessed dark louvred attic vent, with a steamed timber arch and
    # tilted slats. A solid backing keeps it out of the playable wall plane.
    c = V((CX, 8.53, FRONT+.167))
    arc = [(cos(pi*i/16), sin(pi*i/16)) for i in range(17)]
    outline = [c-X*.365-Y*.19, c+X*.365-Y*.19] + [c + X*(u*.365)+Y*(v*.365) for u,v in arc]
    prism("Shell_DarkOak", outline, Z*.048)
    for i in range(7):
        h = -.145 + i*.073
        w = sqrt(.36**2 - max(h+.035, 0)**2)
        prism("Shell_Sage", [c + Y*(h+dy) + Z*dz for dy,dz in ((.025,.024),(.02,.047),(-.012,.076),(-.029,.058))],
              X * (2*w))
    for role, radius, width, z in (("Ivory", .397, .068, .059), ("Juniper", .452, .048, .052)):
        points = [c + X*(u*radius) + Y*(v*radius) + Z*z for u,v in arc]
        for a,b in zip(points,points[1:]):
            girder("Shell_"+role, a, b, width, .064)
        for side in (-1,1):
            plank("Shell_"+role, c + X*side*radius - Y*.11 + Z*z, (width,.23,.064))
    plank("Shell_Ivory", c - Y*.218 + Z*.04, (1.01,.064,.125))
    plank("Shell_Juniper", c - Y*.268 + Z*.019, (.84,.046,.069))


def porch():
    wall, posts = FRONT, 4.82
    # The opening, low bench and clear door sweep all use the original
    # landing supports. The outer two posts are also seasonal lamp anchors.
    for side in (-1, 1):
        x = DOOR + side*1.04
        p = V((x, 0, posts))
        plank("Porch_Juniper", p+Y*.326, (.17,.652,.17))
        spindle("Porch_Juniper", p, Y, [(.084,.65),(.104,.68),(.104,.755),(.078,.785),
                (.064,.85),(.074,.92),(.066,1.075),(.057,1.65),(.062,1.76),
                (.09,1.825),(.099,1.88),(.099,1.918),(.069,1.955),(.073,2.025)], 12)
        plank("Porch_Juniper", p+Y*2.186, (.17,.36,.17))
        for h, width in ((.082,.194),(.648,.198),(.771,.177),(1.916,.203),(2.024,.185),(2.327,.216)):
            plank("Porch_Ivory", p+Y*h, (width,.046,width))
        for h in (.827, 1.782):
            spindle("Porch_Sage", p, Y, [(.072,h-.027),(.086,h-.014),(.086,h+.01),(.073,h+.024)])
        # Sawn knee and a fine inner brace leave an open triangular light.
        girder("Porch_Ivory", p+Y*1.985, p-X*side*.415+Y*2.37, .094, .10)
        plank("Porch_Juniper", (x,2.406,4.27), (.144,.162,1.245))
        plank("Porch_Sage", (x,2.34,4.29), (.155,.032,1.19))
        plank("Porch_Juniper", (DOOR+side*.738,1.15,wall+.166), (.167,2.3,.085))
        plank("Porch_Ivory", (DOOR+side*.679,1.139,wall+.212), (.053,2.278,.036))
        plank("Porch_Ivory", (DOOR+side*.825,1.16,wall+.171), (.039,2.32,.066))
        plank("Porch_Sage", (DOOR+side*.741,2.219,wall+.22), (.112,.11,.046))
        # Side screens stop short of the house. The rail terminates in both
        # square blocks, leaving the full centre of the landing for walking.
        plank("Porch_Juniper", (x,.337,3.825), (.127,.674,.143))
        for h, size in ((.133,.096),(.634,.076)):
            plank("Porch_Juniper", (x,h,4.32), (.099,size,.89))
        plank("Porch_Ivory", (x,.694,4.32), (.14,.043,.89))
        for j in range(6):
            z = 3.954 + j*.145
            waist = [(.052,.18),(.052,.235),(.032,.27),(.051,.33),
                     (.031,.40),(.052,.49),(.052,.607)]
            contour = [(x,y,z+q) for q,y in waist] + [(x,y,z-q) for q,y in reversed(waist)]
            prism("Porch_Sage" if j % 3 == 2 else "Porch_Ivory", contour, X*.038)
        for i in range(5):
            plank("Porch_DarkOak", (x,2.489,3.852+i*.273), (.218,.084,.085))
    plank("Porch_Ivory", (DOOR,2.303,wall+.188), (1.721,.112,.112))
    plank("Porch_Juniper", (DOOR,2.396,wall+.195), (1.879,.075,.105))
    plank("Porch_Juniper", (DOOR,2.435,posts), (2.31,.155,.166))
    plank("Porch_Ivory", (DOOR,2.529,posts), (2.44,.05,.216))
    # A real boarded pediment. Reveal a small open fan of braces below it.
    ridge, run, rise = 3.242, 1.445, .705
    for side in (-1,1):
        slope = rise/run
        direction = V((side,-slope,0)).normalized()
        normal = V((side*slope,1,0)).normalized()
        end = V((DOOR + side*run, ridge-rise, 4.452))
        apex = V((DOOR,ridge,4.452))
        for i in range(8):
            centre = (apex+end)*.5 + Z*((i-3.5)*.199)
            near = centre-direction*(run*sqrt(1+slope*slope)/2)
            far = centre+direction*(run*sqrt(1+slope*slope)/2)
            girder("Porch_Larch", near-normal*.033, far-normal*.033, .066, .196)
        for name, height, thick in (("Metal",.016,.031),("Snow",.070,.072)):
            role = ("Winter_" if name == "Snow" else "Porch_") + name
            girder(role, apex+normal*height, end+normal*height, thick, 1.622)
        for dz in (-.63,-.23,.17,.57):
            girder("Porch_Tin", apex+normal*.045+Z*dz, end+normal*.045+Z*dz, .036,.016)
        girder("Porch_Juniper", apex+Z*.73-Y*.10, end+Z*.73-Y*.10, .145, .115)
        girder("Porch_Ivory", apex+Z*.817-Y*.029, end+Z*.817-Y*.029, .104, .078)
        lo, hi = sorted((apex+Z*.782-Y*.095, end+Z*.782-Y*.095),key=lambda p:p.x)
        fret("Porch_Ivory", lo, hi, .152, 8, .036)
        for i in range(4):
            t = .16 + .17*i
            girder("Porch_Sage", (DOOR+side*.048,2.55,posts),
                   (DOOR+side*(.05 + run*t),ridge-rise*t-.085,posts),.043,.061)
    rod("Porch_Tin",(DOOR,ridge+.025,3.655),(DOOR,ridge+.025,5.305),.063)
    plank("Porch_Ivory", (DOOR,2.871,posts), (.079,.638,.089))
    spindle("Porch_Ivory", (DOOR,3.11,5.274), Y,
            [(.012,-.228),(.047,-.187),(.052,-.15),(.028,-.116),(.045,-.081),
             (.047,.113),(.026,.152),(.041,.183),(.032,.215),(.008,.257)])
    # Narrow boot bench to the left, bolted to the screen posts.
    for dx in (-.064, .064):
        plank("Porch_Larch", (DOOR-.87+dx,.46,4.213), (.121,.048,.713))
    for z in (3.943,4.483):
        plank("Porch_Juniper", (DOOR-.87,.217,z), (.22,.437,.056))
        for dx in (-.064,.064):
            rod("Porch_Iron", (DOOR-.87+dx,.481,z),(DOOR-.87+dx,.487,z),.009,8)
    # Goose-neck bracket and old spun enamel shade. The glass is a separate
    # material batch so sunset can light the bulb without tinting the wall.
    base = V((DOOR+.89,1.925,wall+.22))
    plank("Porch_Iron",base,(.14,.213,.069))
    rod("Porch_Iron",base,base+Z*.198,.018)
    rod("Porch_Iron",base+Z*.198,base+Z*.198-Y*.064,.019)
    lamp = base+Z*.198-Y*.054
    spindle("Porch_Iron",lamp,Y,[(.134,-.102),(.132,-.08),(.072,-.043),(.043,-.021),(.036,.015)],18)
    spindle("Porch_Lamp",lamp,Y,[(.014,-.204),(.043,-.195),(.062,-.164),(.058,-.116),(.047,-.087)],18)
    spindle("Porch_Iron",lamp,Y,[(.038,-.213),(.055,-.206),(.062,-.19),(.063,-.183)])


def flue():
    x, z = D["FlueX"], D["FlueZ"]
    penetration = D["Ridge"] - (CX-x)*SLOPE
    foot, cap = D["Eave"]+.12, penetration+1.10
    plank("Chimney_Lime", (x,(foot+cap)/2,z),(.34,cap-foot,.34))
    plank("Shell_Iron", (x,penetration+.183,z),(.65,.025,.62), atan2(SLOPE,1))
    plank("Shell_Tin", (x,penetration+.258,z),(.386,.182,.394))
    for height, width in ((cap-.155,.378),(cap-.056,.438),(cap+.015,.466)):
        plank("Chimney_Lime", (x,height,z),(width,.073,width))
    plank("Shell_Iron", (x,cap+.054,z),(.276,.009,.276))
    for side in (-1,1):
        for end in (-1,1):
            plank("Shell_Iron", (x+side*.151,cap+.146,z+end*.141),(.032,.21,.03))
        plank("Shell_Tin", (x+side*.128,cap+.284,z),(.286,.029,.527),-side*.35)
        plank("Winter_Snow", (x+side*.129,cap+.311,z),(.284,.035,.525),-side*.35)


def keepsakes():
    # The entire box is moved by the existing discovery. Coordinates are
    # local to the crate, including the lid and the bent carrying handles.
    for sign in (-1,1):
        for i in range(4):
            role = "Crate_Larch" if i != 2 else "Crate_Cedar"
            plank(role, (0,.075+i*.094,.282*sign),(.82,.09,.033))
            plank("Crate_Larch", (.39*sign,.075+i*.094,0),(.032,.09,.53))
        for end in (-1,1):
            plank("Crate_DarkOak", (.305*end,.218,.314*sign),(.094,.407,.031))
            for h in (.064,.36):
                rod("Crate_Iron", (.305*end,h,.328*sign),(.305*end,h,.335*sign),.009,8)
        plank("Crate_DarkOak", (.273*sign,.023,0),(.073,.046,.592))
        plank("Crate_DarkOak", (.273*sign,.46,0),(.073,.026,.625))
        rod("Crate_Iron", (.43*sign,.26,-.091),(.43*sign,.26,.091),.012)
        for end in (-1,1):
            rod("Crate_Iron", (.4*sign,.305,.091*end),(.43*sign,.26,.091*end),.011)
    for i in range(6):
        plank("Crate_Cedar" if i%3 else "Crate_Larch", (0,.426,i*.106-.265),(.87,.037,.103))
    # One soft glove with a separate little repair on the thumb. Keep the
    # original 'red patch' owner so the game can reveal it at the right beat.
    spindle("Mitten_Yarn", (0,0,0), Z, [(.063,-.11),(.081,-.074),(.086,-.02),
            (.084,.055),(.073,.089),(.042,.114),(.009,.12)], 20, .52)
    spindle("Mitten_Rib", (0,0,0), Z, [(.071,-.145),(.073,-.139),(.075,-.081),(.068,-.074)], 16,.59)
    for i in range(10):
        x = -.063 + i*.014
        y = .043*sqrt(1-(x/.075)**2)
        rod("Mitten_Rib", (x,y,-.138), (x,y+.002,-.081), .003, 6)
    spindle("Mitten_Yarn", (.044,.006,-.04), (.72,.047,1), [(.04,0),(.038,.054),(.032,.091),(.016,.11)], 12,.86)
    patch = V((.084,.043,.018))
    plank("Mitten_Patch",patch,(.048,.008,.042),-.14)
    for i in range(4):
        z = -.016 + i*.011
        rod("Mitten_Patch",patch+V((.018,.004,z)),patch+V((.029,.001,z)),.0018,6)


def make_objects():
    # One mesh for each material per moving/static group. Normals and UVs are
    # baked here so the loading thread doesn't have to rebuild the mouldings.
    materials = {}
    for role, (points, faces) in parts.items():
        name = role.split("_")[-1]
        if name not in materials:
            material = bpy.data.materials.new(name)
            rgb = [int(FINISH[name][i:i+2],16)/255 for i in (0,2,4)]
            material.diffuse_color = [c**2.2 for c in rgb]+[1.]
            material.roughness = .57 if name in ("Metal","Iron","Tin") else .83
            materials[name] = material
        mesh = bpy.data.meshes.new(role)
        mesh.from_pydata([(p.x,-p.z,p.y) for p in points], [], faces)
        mesh.materials.append(materials[name])
        bm = bmesh.new()
        bm.from_mesh(mesh)
        bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
        # Mill the close-up timber only. Raking long lines and cut fretwork
        # stay sharp and cheap enough to read as silhouettes from the street.
        if role.startswith(("Porch_", "Crate_")) and name in ("Juniper","Larch","Cedar","DarkOak"):
            edges = [e for e in bm.edges if e.calc_length() > .27 and e.calc_face_angle(0) > 1.15]
            bmesh.ops.bevel(bm, geom=edges, offset=.004, segments=1, affect="EDGES", clamp_overlap=True)
        bmesh.ops.triangulate(bm, faces=list(bm.faces))
        bm.normal_update()
        bm.to_mesh(mesh)
        bm.free()
        mesh.update()
        uv = mesh.uv_layers.new(name="Metres")
        for tri in mesh.polygons:
            axis = max(range(3),key=lambda i:abs(tri.normal[i]))
            u,v = ((1,2),(0,2),(0,1))[axis]
            for i in tri.loop_indices:
                p = mesh.vertices[mesh.loops[i].vertex_index].co
                uv.data[i].uv = p[u],p[v]
        obj = bpy.data.objects.new(role,mesh)
        bpy.context.scene.collection.objects.link(obj)
    print("Baked batches:",len(parts),"triangles:",sum(len(obj.data.polygons) for obj in bpy.context.scene.objects))


def export():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    mansard()
    trim()
    porch()
    flue()
    keepsakes()
    make_objects()
    bpy.ops.export_scene.gltf(filepath=str(OUTPUT), export_format="GLB", export_yup=True,
                              export_animations=False, export_cameras=False, export_lights=False)


if __name__ == "__main__":
    export()
