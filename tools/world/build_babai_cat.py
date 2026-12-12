"""Yard tabby. Blender 4.5, no external models or texture inputs.

blender --background --factory-startup --python tools/world/build_babai_cat.py
The survey uses metres in Godot (+Y up, +Z nose). Each of the eight moving
parts carries its coat in COLOR_0; they share one non-metallic material.
"""
from math import cos, sin, tau, pi
from pathlib import Path

import bpy
import bmesh
from mathutils import Vector

OUT = Path(__file__).resolve().parents[2] / "game/assets/generated/babai_cat.glb"
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene


def coord(point):
    x, y, z = point
    return Vector((x, -z, y))


def rgb(s):
    return Vector(tuple((int(s[i:i+2], 16)/255.)**2.2 for i in (0, 2, 4)))


def lerp(a, b, t):
    return a.lerp(b, max(0., min(1., t)))


cream, white = rgb("edc49a"), rgb("fff1d9")
light, ginger, russet, dark = [rgb(s) for s in ("eda963", "ce6d35", "a04720", "683523")]
outline, nose, pink = rgb("402424"), rgb("995749"), rgb("cf8e76")
material = bpy.data.materials.new("Brush coat")
material.use_nodes = True
material.use_backface_culling = True
mat_nodes = material.node_tree.nodes
bsdf = mat_nodes.get("Principled BSDF")
bsdf.inputs["Roughness"].default_value = .92
colour_node = mat_nodes.new("ShaderNodeVertexColor")
colour_node.layer_name = "Coat"
material.node_tree.links.new(colour_node.outputs["Color"], bsdf.inputs["Base Color"])


def catmull(seq, count):
    # Section spacing is controlled at the joints. Never extrapolate the ends.
    values = [Vector(data) for data in seq]
    for i in range(len(values)-1):
        a,b,c,d = [values[max(0,min(i+j,len(values)-1))] for j in (-1,0,1,2)]
        for k in range(count):
            t = k/count
            yield .5 * (2*b+(c-a)*t+(2*a-5*b+4*c-d)*t*t+(-a+3*b-3*c+d)*t*t*t)
    yield values[-1]


class Part:
    def __init__(self, name, joint, parent):
        self.name, self.joint, self.parent = name, Vector(joint), parent
        self.pts, self.colors, self.faces = [], [], []

    def loop(self, points, paint):
        start = len(self.pts)
        for point in points:
            p = Vector(point)
            self.pts.append(coord(p-self.joint))
            if callable(paint):
                shade = paint(*p)
                # Tiny value changes break up the large smooth colour bands.
                shade *= 1 + .055*sin(p.x*421+p.y*790+p.z*517) + .035*sin(p.z*867-p.y*511)
            else:
                shade = paint
            self.colors.append(shade)
        return list(range(start, len(self.pts)))

    def loft(self, loops):
        self.faces += [loops[0][::-1], loops[-1]]
        for a,b in zip(loops,loops[1:]):
            for k in range(len(a)):
                self.faces.append((a[k-1], a[k], b[k], b[k-1]))

    def vertical(self, sections, paint, sides=18, steps=2):
        loops = []
        # section: height, centre X, centre Z, lateral radius, sagittal radius
        for y, x, z, rx, rz in catmull(sections, steps):
            loops.append(self.loop(((x+max(.0001,rx)*cos(a*tau/sides),y,
                                     z+max(.0001,rz)*sin(a*tau/sides)) for a in range(sides)),paint))
        self.loft(loops)

    def oval(self, centre, radii, paint, sides=14, levels=7, roll=0, yaw=0):
        loops = []
        for j in range(levels+1):
            t = -.498*pi + .996*pi*j/levels
            points = []
            for i in range(sides):
                phi = tau*i/sides
                x,y,z = radii[0]*cos(t)*cos(phi),radii[1]*sin(t),radii[2]*cos(t)*sin(phi)
                x,y = x*cos(roll)-y*sin(roll), y*cos(roll)+x*sin(roll)
                x,z = x*cos(yaw)+z*sin(yaw), z*cos(yaw)-x*sin(yaw)
                points.append(Vector(centre)+Vector((x,y,z)))
            loops.append(self.loop(points,paint))
        self.loft(loops)

    def curve(self, sections, paint, sides=9, steps=2):
        values = list(catmull(sections, steps))
        previous = Vector((1,0,0))
        loops = []
        for j,v in enumerate(values):
            p = Vector(v[:3])
            tangent = (Vector(values[min(j+1,len(values)-1)][:3])-Vector(values[max(0,j-1)][:3])).normalized()
            if abs(previous.dot(tangent)) > .999:
                previous = tangent.orthogonal()
            up = tangent.cross(previous).normalized()
            previous = up.cross(tangent).normalized()
            loops.append(self.loop((p+(previous*cos(i*tau/sides)+up*sin(i*tau/sides))*max(.00008,v[3])
                                    for i in range(sides)),paint))
        self.loft(loops)

    def finish(self):
        mesh = bpy.data.meshes.new(self.name)
        mesh.from_pydata(self.pts, [], self.faces)
        bm = bmesh.new()
        bm.from_mesh(mesh)
        bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
        bmesh.ops.triangulate(bm, faces=list(bm.faces))
        bm.to_mesh(mesh)
        bm.free()
        for f in mesh.polygons:
            f.use_smooth = True
        color = mesh.color_attributes.new(name="Coat", type="BYTE_COLOR", domain="POINT")
        for value, item in zip(self.colors, color.data):
            item.color = (*value,1)
        mesh.color_attributes.active_color = color
        mesh.materials.append(material)
        mesh.update()
        self.node = bpy.data.objects.new(self.name,mesh)
        scene.collection.objects.link(self.node)
        self.node.parent = self.parent.node if isinstance(self.parent,Part) else self.parent
        self.node.location = coord(self.joint - (self.parent.joint if isinstance(self.parent,Part) else Vector((0,0,0))))


root = bpy.data.objects.new("AmbientCat",None)
scene.collection.objects.link(root)


def coat(x,y,z):
    # Mackerel markings wrap towards the belly, with a white bib and chin.
    h = (y-.2)/.10
    stripe = cos(93*z + .75*sin(13*z) + 2.64*h + .89*sin(5*h+8*z) + 2.2*x)
    base = lerp(light, ginger, h*.49+.45)
    base = lerp(base,russet,.5*max(0,h) + .18*sin(39*x+15*z))
    base = lerp(base,dark,(stripe-.51)*2.55*min(1.0,1.06+h))
    base = lerp(base,russet,(y-.276)*34)
    base = lerp(base,cream,(-h-.25)*2.0)
    return lerp(base,white, max((.111-y)*90,(z-.127-abs(x)*.50-(y-.18)*.52)*56))


body = Part("CatBody",(0,0,0),root)
loops = []
for z,y,rx,ry in catmull([
        (-.241,.197,.006,.013),(-.222,.202,.064,.071),(-.184,.207,.092,.093),
        (-.133,.203,.096,.092),(-.081,.199,.09,.087),(-.012,.200,.086,.091),
        (.057,.204,.082,.093),(.114,.218,.08,.092),(.151,.236,.074,.084),
        (.183,.247,.057,.061),(.201,.25,.009,.009)],6):
    loops.append(body.loop(((rx*sin(i*tau/32),y+ry*cos(i*tau/32),z) for i in range(32)),coat))
body.loft(loops)
body.finish()


def mask(x,y,z):
    s = abs(x)
    top = lerp(light, ginger, (y-.273)*15)
    top = lerp(top,russet, (.152-z)*12)
    if y > .299:
        mark = cos(206*s-51*y+1.6*sin(s*36))
        top = lerp(top,dark,(mark-.27)*2.4*min(1.,(y-.299)*48))
    else:
        mark = cos(255*(y+.22*z) + .5*sin(110*z))
        top = lerp(top,russet, (mark-.12)*2*min(1.,(s-.024)*38))
    top = lerp(top,cream, (.280-y)*39)
    return lerp(top, white, max((.254-y)*125, (.008+max(0,.302-y)*.51-s)*190) if z > .15 else (.239-y)*91)


head = Part("CatHead",(0,.258,.115),root)
head.vertical([
    (.203,0,.186,.018,.024),(.213,0,.191,.047,.042),(.234,0,.193,.072,.054),
    (.258,0,.19,.085,.064),(.289,0,.185,.086,.070),(.316,0,.181,.074,.065),
    (.334,0,.178,.057,.050),(.345,0,.175,.038,.033),(.350,0,.174,.004,.004)
],mask,40,4)
for sign in (-1,1):
    head.vertical([
        (.300,.047*sign,.182,.039,.037),(.32,.048*sign,.180,.037,.032),
        (.34,.055*sign,.170,.03,.024),(.369,.066*sign,.156,.016,.014),
        (.387,.072*sign,.15,.006,.007),(.390,.073*sign,.148,.002,.003)],
        lambda x,y,z: lerp(ginger,dark,(y-.332)*17),16,2)
    head.vertical([
        (.315,.054*sign,.206,.019,.005),(.327,.055*sign,.205,.023,.005),
        (.35,.061*sign,.187,.014,.006),(.378,.071*sign,.16,.002,.003)],
        lambda x,y,z: lerp(cream,pink,(y-.312)*35),12,2)
    head.oval((sign*.022,.25,.253),(.032,.023,.02),white,18,8)
    head.curve([(sign*.016,.304,.249,.0015), (sign*.030,.309,.245,.0024),
                (sign*.046,.309,.234,.0024),(sign*.058,.305,.223,.0006)],cream)
    # Whiskers lie below the eyes and clear their blink envelope.
    for i in range(3):
        y = .245+i*.006
        head.oval((sign*(.031+i*.003),y,.27-i*.001),(.0016,.0016,.0013),russet,7,4)
        head.curve([(sign*.029,y,.268,.00085),(sign*.070,y+.003,.29,.00063),
                    (sign*.124,(y-.018+i*.009),.295-i*.008,.00023)],white,5,3)
    head.curve([(0,.246,.272,.0015),(sign*.009,.241,.272,.0013),
                (sign*.021,.242,.272,.0005)],outline,6,2)
head.oval((0,.231,.248),(.026,.013,.017),cream)
head.vertical([(.249,0,.273,.002,.002),(.26,0,.273,.012,.006),
               (.264,0,.272,.013,.004),(.266,0,.271,.006,.003)],nose,12,2)
head.curve([(0,.258,.276,.0016),(0,.247,.272,.0014)],outline,6)
head.finish()

eyes = Part("CatEyes",(0,.294,.247),head)
for sign in (-1,1):
    yaw = .38*sign
    for z,rx,ry,rz,tint in [(.246,.0175,.012,.005,outline),(.247,.0146,.010,.005,rgb("9ca554")),
                            (.251,.0067,.009,.002,rgb("211f16"))]:
        eyes.oval((sign*(.033+(z-.246)*.38),.294,z),(rx,ry,rz),tint,16,7,sign*.15,yaw)
    eyes.oval((sign*.035-.003,.298,.253),(.0023,.0023,.00135),rgb("fff6db"),9,5)
eyes.finish()


for side, sign in (("L",1),("R",-1)):
    for rear in (True,False):
        x,z = ((.062,-.162) if rear else (.054,.125))
        x *= sign
        h = .204 if rear else .211
        foot = (-.179 if rear else .146) + sign*(.009 if rear else .016)
        leg = Part("CatLeg"+("Back" if rear else "Front")+side,(x,h,z),root)

        def sock(a,y,c):
            mark = .048+.019*sign+.021*rear + .009*sin(84*c+sign)
            burnt = lerp(light, ginger, y*5)
            burnt = lerp(burnt,russet,.65*cos(143*y+31*a+sign*2)+.18)
            return lerp(burnt,white,(mark-y)*180)

        rings = [
            (.012,x,foot+.006,.021,.027),(.021,x,foot,.022,.026),
            (.036,x,foot-.007,.018,.02),(.066,x,foot-.012,.019,.021)]
        if rear:
            rings += [(.091,x,-.21,.021,.023),(.11,x,-.197,.025,.032),
                      (.14,x,-.162,.032,.048),(.17,x,-.150,.044,.058),
                      (.211,x*.93,-.164,.041,.066),(.246,x*.79,-.171,.031,.048),(.273,x*.72,-.171,.009,.011)]
        else:
            rings += [(.093,x,.132,.020,.023),(.133,x,.116,.024,.027),
                      (.164,x,.111,.028,.034),(.194,x,.12,.032,.038),
                      (.23,x*.92,.124,.027,.034),(.255,x*.78,.128,.012,.014)]
        leg.vertical(rings,sock,16,2)
        leg.oval((x,.018,foot+.014),(.027,.018,.036),white,14,7)
        for k in (-1,0,1):
            leg.oval((x+k*.015,.013,foot+.033-.002*abs(k)),(.010,.012,.015),white,8,5)
        leg.finish()

tail = Part("CatTail",(0,.205,-.218),root)
def tail_paint(x,y,z):
    t = .205+z-(y-.205)*.91
    copper = lerp(ginger,dark,.24+.78*cos(108*t))
    return lerp(copper,white,(y-.46)*72)

tail.curve([(0,.204,-.195,.021),(0,.205,-.231,.028),(.005,.231,-.266,.026),
            (.015,.289,-.291,.025),(.021,.359,-.3,.024),(.030,.420,-.29,.023),
            (.046,.466,-.273,.021),(.066,.486,-.245,.019),
            (.081,.484,-.216,.017),(.089,.476,-.202,.013),(.093,.469,-.195,.003)],
           tail_paint,14,4)
tail.finish()
print("Yard cat triangles",sum(len(obj.data.polygons) for obj in scene.objects if obj.type=="MESH"))
bpy.ops.export_scene.gltf(filepath=str(OUT), export_format="GLB", export_yup=True,
                          export_animations=False, export_cameras=False, export_lights=False,
                          export_vertex_color="ACTIVE", export_all_vertex_colors=False)
