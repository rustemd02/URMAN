extends RefCounted
# For the marcteuber-based URMAN Niva (revision 6). Coordinates in metres.
# Batch by finish once per model. Never modify a shared imported material.
static var wheel: ArrayMesh
static var nose: ArrayMesh
var batches := {}
const TYRE = "202225"
const TREAD = "292b2e"
const BLACK = "101318"
const IRON = "444952"
const STEEL = "bbc1c4"
const BRIGHT = "e0e4ea"
const RED = "a9152a"

func add(color, primitive, p, rotation = Basis.IDENTITY):
    if not batches.has(color):
        batches[color] = SurfaceTool.new()
    batches[color].append_from(primitive, 0, Transform3D(rotation, p))

func box(color, p, size, rotation = Basis.IDENTITY):
    var b = BoxMesh.new()
    b.size = size
    add(color, b, p, rotation)

func drum(color, p, r, depth, sides = 48):
    var c = CylinderMesh.new()
    c.radial_segments = sides
    c.rings = 0
    c.top_radius = r
    c.bottom_radius = r
    c.height = depth
    add(color,c,p,Basis(Vector3.BACK,-PI/2))

func ring(color,p,r,thickness,face=false):
    var t = TorusMesh.new()
    t.inner_radius = r-thickness
    t.outer_radius = r+thickness
    t.rings = 64
    t.ring_segments = 8
    add(color,t,p,Basis(Vector3.RIGHT if face else Vector3.BACK,PI/2))

func finish():
    var mesh = ArrayMesh.new()
    for color in batches:
        var mat = StandardMaterial3D.new()
        mat.albedo_color = Color(color)
        mat.roughness = 0.79
        if color in [IRON,STEEL,BRIGHT]:
            mat.metallic = 0.73
            mat.roughness = 0.24 if color == BRIGHT else 0.38
        elif color == RED:
            mat.roughness = 0.2
        batches[color].set_material(mat)
        batches[color].commit(mesh)
    batches.clear()
    return mesh

func build_wheel():
    # Revolve a continuous sidewall and rounded shoulders about local X.
    var profile = [Vector2(-94,202),Vector2(-95,255),Vector2(-90,309),
        Vector2(-74,336),Vector2(74,336),Vector2(90,309),Vector2(95,255),
        Vector2(94,202),Vector2(-94,202)]
    var st = SurfaceTool.new()
    st.begin(Mesh.PRIMITIVE_TRIANGLES)
    for i in 72:
        for j in range(profile.size()-1):
            for corner in [0,1,2,2,1,3]:
                var q = profile[j+(corner&1)] * 0.001
                var a = TAU*(i+(corner>>1))/72
                st.add_vertex(Vector3(q.x,q.y*cos(a),q.y*sin(a)))
    st.generate_normals()
    st.index()
    batches[TYRE] = st
    for i in 56:
        for lane in [-2,-1,1,2]:
            var rot = Basis(Vector3.RIGHT,TAU*(i+0.21*(abs(lane)-1))/56)
            var p = Vector3(sign(lane)*(0.019 if abs(lane)==1 else 0.057),0.339,0)
            box(TREAD,rot*p,Vector3(0.034,0.010,0.023),rot*Basis(Vector3.UP,sign(lane)*0.32))
    for side in [-1,1]:
        ring(TREAD,Vector3(side*0.092,0,0),0.287,0.002)
        ring(TREAD,Vector3(side*0.093,0,0),0.229,0.002)
    drum(IRON,Vector3.ZERO,0.211,0.124)
    drum(STEEL,Vector3(0.061,0,0),0.206,0.015)
    ring(BRIGHT,Vector3(0.080,0,0),0.203,0.009)
    ring(STEEL,Vector3(0.068,0,0),0.185,0.013)
    drum(STEEL,Vector3(0.072,0,0),0.108,0.019)
    ring(BRIGHT,Vector3(0.079,0,0),0.106,0.004)
    for i in 10:
        var rot = Basis(Vector3.RIGHT,TAU*i/10)
        var vent = rot*Vector3(0.069,0.143,0)
        drum(IRON,vent,0.026,0.003,20)
        drum(BLACK,vent+Vector3.RIGHT*0.002,0.022,0.002,20)
        if i%2 == 0:
            var bolt = rot*Vector3(0.083,0.070,0)
            drum(IRON,bolt,0.017,0.004,16)
            drum(BRIGHT,bolt+Vector3.RIGHT*0.005,0.011,0.012,6)
    for i in 72:
        var rot = Basis(Vector3.RIGHT,TAU*i/72)
        box(TREAD,rot*Vector3(0.091,0.301,0),Vector3(0.006,0.016,0.004),rot)
    drum(IRON,Vector3(0.084,0,0),0.046,0.011)
    drum(BRIGHT,Vector3(0.089,0,0),0.039,0.009)
    drum(BLACK,Vector3(0.093,0,0),0.030,0.003)
    return finish()

func stripe(a,b):
    var d = b-a
    box(BRIGHT,(a+b)/2,Vector3(d.length()+0.002,0.004,0.004),Basis(Vector3.BACK,atan2(d.y,d.x)))

func build_nose():
    box(BLACK,Vector3(0,0.782,-1.763),Vector3(1.075,0.175,0.026))
    for i in range(-14,15):
        box("25292d",Vector3(i*0.036,0.782,-1.778),Vector3(0.006,0.157,0.006))
    for i in range(-3,4):
        var y = 0.782+i*0.021
        box(IRON,Vector3(0,y,-1.787),Vector3(1.06,0.010,0.018),Basis(Vector3.RIGHT,0.18))
        box(STEEL,Vector3(0,y+0.003,-1.797),Vector3(1.056,0.0025,0.002))
    for s in [-1,1]:
        box(STEEL,Vector3(0,0.782+s*0.086,-1.788),Vector3(1.08,0.006,0.016))
        box(BLACK,Vector3(s*0.534,0.782,-1.781),Vector3(0.014,0.175,0.03))
        box(BLACK,Vector3(s*0.619,0.783,-1.711),Vector3(0.168,0.168,0.012))
        ring(BLACK,Vector3(s*0.622,0.783,-1.739),0.081,0.011,true)
        ring(BRIGHT,Vector3(s*0.622,0.783,-1.751),0.075,0.005,true)
        # Rubber bumper ends and brushed aluminium strip behind the number plate.
        box(BLACK,Vector3(s*0.774,0.537,-1.778),Vector3(0.123,0.115,0.229))
        box(IRON,Vector3(s*0.775,0.542,-1.894),Vector3(0.108,0.014,0.004))
    box(STEEL,Vector3(0,0.537,-1.836),Vector3(1.47,0.111,0.098))
    box(BLACK,Vector3(0,0.529,-1.886),Vector3(1.46,0.025,0.006))
    box(BRIGHT,Vector3(0,0.782,-1.802),Vector3(0.080,0.104,0.012))
    box(RED,Vector3(0,0.782,-1.810),Vector3(0.070,0.094,0.006))
    # Raised sail and hull following the existing inset.
    var line = [Vector2(-24,-8),Vector2(-14,-21),Vector2(12,-21),Vector2(24,-8),
        Vector2(0,-8),Vector2(0,32),Vector2(-19,3),Vector2(0,3)]
    for i in range(1,line.size()):
        stripe(Vector3(line[i-1].x,782+line[i-1].y,-1816)*0.001,
            Vector3(line[i].x,782+line[i].y,-1816)*0.001)
    return finish()

func apply_to(car):
    var body = car.get_node("NivaBody")
    if body.has_node("BabayFront"): return
    if not wheel:
        wheel = build_wheel()
        nose = build_nose()
    for part in car.find_children("*","MeshInstance3D",true,false):
        if part.name == "RoadWheelMesh":
            part.mesh = wheel
            for i in wheel.get_surface_count():
                part.set_surface_override_material(i,null)
        elif part.name in ["NivaBody","NivaHood","NivaHatch"]:
            for i in part.mesh.get_surface_count():
                var slot = part.mesh.surface_get_material(i).resource_name
                if slot == "NivaTrim":
                    var trim = StandardMaterial3D.new()
                    trim.albedo_color = Color("292b30")
                    trim.metallic = 0.32
                    trim.roughness = 0.42
                    part.set_surface_override_material(i,trim)
                if slot != "NivaEnamel": continue
                var mat = part.get_active_material(i).duplicate()
                mat.albedo_texture = null
                mat.albedo_color = Color("a3182b")
                mat.metallic_texture = null
                mat.roughness_texture = null
                mat.metallic = 0.52
                mat.roughness = 0.31
                mat.normal_scale = 0.16
                mat.clearcoat_enabled = true
                mat.clearcoat = 0.86
                mat.clearcoat_roughness = 0.15
                part.set_surface_override_material(i,mat)
    var front = MeshInstance3D.new()
    front.name = "BabayFront"
    front.mesh = nose
    body.add_child(front)
