extends Node3D
# For the marcteuber-based URMAN Niva (revision 6). Coordinates in metres.
# Batch by finish once per model. Never modify a shared imported material.
static var wheel: ArrayMesh
static var nose: ArrayMesh
var batches := {}
const TYRE = "2b2929"
const TREAD = "373537"
const BLACK = "101318"
const IRON = "444952"
const STEEL = "a5a29b"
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

# Curved stamped disc. Each sector bridges a true opening to the rim and hub.
func build_dish():
    var st = SurfaceTool.new()
    st.begin(Mesh.PRIMITIVE_TRIANGLES)
    for sector in 10:
        var rot = Basis(Vector3.RIGHT,sector*TAU/10)
        var last = []
        for j in 17:
            var a = j*TAU/16
            var v = Vector2(cos(a),sin(a))
            var edge = v/maxf(abs(v.x),abs(v.y))
            var r = .142+.039*edge.x
            var t = edge.y*PI/10
            var lip = Vector3(.057,.142+.022*v.x,.031*v.y)
            var row = [rot*Vector3(.067-.012*edge.x,r*cos(t),r*sin(t)),
                rot*Vector3(.065-.007*v.x,.142+.026*v.x,.035*v.y),
                rot*lip,rot*(lip-Vector3(.013,0,0))]
            if j:
                for l in 3:
                    for idx in [0,2,1,2,3,1]:
                        st.add_vertex((row if idx&1 else last)[l+(idx>>1)])
            last = row
    st.generate_normals()
    st.index()
    batches[STEEL] = st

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
    build_dish()
    drum(BLACK,Vector3(-.026,0,0),0.211,0.094)
    ring(IRON,Vector3(.038,0,0),.19,.019)
    ring(BRIGHT,Vector3(0.080,0,0),0.203,0.009)
    ring(STEEL,Vector3(0.061,0,0),0.188,0.016)
    drum(STEEL,Vector3(0.072,0,0),0.108,0.019)
    ring(BRIGHT,Vector3(0.079,0,0),0.106,0.004)
    for i in 10:
        var rot = Basis(Vector3.RIGHT,TAU*i/10)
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
    box(BLACK,Vector3(0,.783,-1.699),Vector3(1.424,.187,.025))
    box(BLACK,Vector3(0,0.783,-1.763),Vector3(1.075,0.175,0.026))
    for i in range(-9,10):
        box("25292d",Vector3(i*0.056,0.783,-1.778),Vector3(0.006,0.157,0.006))
    for i in range(-4,5):
        var y = 0.783+i*0.018
        box("303335",Vector3(0,y,-1.787),Vector3(1.06,0.008,0.018))
        box("727574",Vector3(0,y+0.002,-1.796),Vector3(1.056,0.002,0.002))
    for s in [-1,1]:
        box(STEEL,Vector3(0,0.783+s*0.086,-1.788),Vector3(1.08,0.006,0.016))
        box(BLACK,Vector3(s*0.534,0.783,-1.781),Vector3(0.014,0.175,0.03))
        box(BLACK,Vector3(s*0.619,0.783,-1.711),Vector3(0.178,0.178,0.012))
        ring(BLACK,Vector3(s*0.622,0.783,-1.739),0.081,0.011,true)
        ring(BRIGHT,Vector3(s*0.622,0.783,-1.751),0.075,0.005,true)
        # Rubber bumper ends and brushed aluminium strip behind the number plate.
        box(BLACK,Vector3(s*0.774,0.537,-1.778),Vector3(0.123,0.115,0.229))
        box(IRON,Vector3(s*0.775,0.542,-1.894),Vector3(0.108,0.014,0.004))
    box(STEEL,Vector3(0,0.537,-1.836),Vector3(1.47,0.111,0.098))
    box(BLACK,Vector3(0,0.529,-1.886),Vector3(1.46,0.025,0.006))
    # Sump guard and rolled leading lip between the lower arm mounts.
    box("43484b",Vector3(0,.243,-1.23),Vector3(.58,.019,.54))
    box(IRON,Vector3(0,.302,-1.594),Vector3(.58,.020,.239),Basis(Vector3.RIGHT,.55))
    for side in [-1,1]:
        box(STEEL,Vector3(side*.863,1.080,.389),Vector3(.009,.010,.141))
        box(IRON,Vector3(side*.863,1.051,.389),Vector3(.007,.009,.106))
        box(BLACK,Vector3(side*.851,.458,-.06),Vector3(.023,.037,1.40))
    box(STEEL,Vector3(0,.535,2.008),Vector3(1.46,.104,.024))
    box(BLACK,Vector3(0,.528,2.022),Vector3(1.46,.025,.006))
    for side in [-1,1]:
        box(BLACK,Vector3(side*.775,.535,1.942),Vector3(.123,.115,.17))
    box(BRIGHT,Vector3(0,0.783,-1.802),Vector3(0.080,0.104,0.012))
    box(RED,Vector3(0,0.783,-1.810),Vector3(0.070,0.094,0.006))
    # Raised sail and hull following the existing inset.
    var line = [Vector2(-24,-8),Vector2(-14,-21),Vector2(12,-21),Vector2(24,-8),
        Vector2(0,-8),Vector2(0,32),Vector2(-19,3),Vector2(0,3)]
    for i in range(1,line.size()):
        stripe(Vector3(line[i-1].x,783+line[i-1].y,-1816)*0.001,
            Vector3(line[i].x,783+line[i].y,-1816)*0.001)
    return finish()

const DIR = "res://scripts/niva_exterior/"
const Paint = preload("lacquer.gdshader")
const Marks = preload("contact_marks.gd")
const Suspension = preload("suspension.gd")
static var grain: ImageTexture
static var art = {}
var marks = Marks.new()

func observe(driver: CharacterBody3D, planar: Vector3):
    # The solver can return several points on the same flat face. Use one
    # centre per collision, otherwise a tiny bump appears as a row of hits.
    var changed = false
    var local = global_basis.inverse()*planar
    for slide in driver.get_slide_collision_count():
        var hit = driver.get_slide_collision(slide)
        var point = Vector3.ZERO
        var strength = 0.0
        var count = 0
        for i in hit.get_collision_count():
            var n = hit.get_normal(i)
            if absf(n.y) > .6: continue
            point += hit.get_position(i)
            strength = maxf(strength,-planar.dot(n))
            count += 1
        if count and contact(to_local(point/count),strength,local):
            changed = true
    return changed

func capture_wear():
    return "" if marks.events.is_empty() else Marshalls.raw_to_base64(marks.events)

func restore_wear(data: String):
    marks.restore(data)
    set_process(true)

func glass_impact(p, speed):
    var end = abs(p.z-.05)>abs(p.x)*2.12
    if end:
        p.x = clampf(p.x,-.45,.45)
        p.y = clampf(p.y,1.29,1.475)
        p.z = -0.59+(p.y-1.17)*1.13 if p.z<0 else 1.47+(1.59-p.y)*.685
    else:
        p.x = signf(p.x)*.727
        p.y = clampf(p.y,1.18,1.46)
        p.z = clampf(p.z,-.24,1.24)
    if marks.apply(p,speed,0.0):
        set_process(true)
        return true
    return false

func contact(p: Vector3, speed: float, velocity: Vector3):
    var end = abs(p.z-.05)>abs(p.x)*2.12
    # The chassis hit box reaches below the sill and outside the painted corners.
    if p.y>1.17 and speed>1.8:
        return glass_impact(p,speed)
    if end:
        p.x = clampf(p.x,-.787,.787)
        p.y = clampf(p.y,.523,1.00)
        if p.y > .86 and p.z < 0: p.y = .904
    else:
        p.y = clampf(p.y,.448,1.055)
        if absf(p.z+1.18)<.35 or absf(p.z-1.10)<.35:
            p.y = maxf(p.y,.806)
    var changed = marks.apply(p,speed,velocity.x if end else velocity.z)
    if changed: set_process(true)
    return changed

func _process(_delta):
    marks.flush()
    set_process(false)

func coating(part, i, color, metallic, roughness, enamel=false):
    var mat = ShaderMaterial.new()
    mat.shader = Paint
    mat.set_shader_parameter("grain",grain)
    mat.set_shader_parameter("abrasion",artwork("scuff"))
    mat.set_shader_parameter("origin",part.position)
    mat.set_shader_parameter("pigment",color)
    mat.set_shader_parameter("metal",metallic)
    mat.set_shader_parameter("finish",roughness)
    mat.set_shader_parameter("enamel",enamel)
    marks.materials.append(mat)
    part.set_surface_override_material(i,mat)

func artwork(key):
    if not art.has(key):
        var path = DIR+key+".png"
        if ResourceLoader.exists(path) and (OS.has_feature("template") or FileAccess.file_exists(path+".import")):
            art[key] = load(path)
        else:
            var img = Image.load_from_file(path)
            img.generate_mipmaps()
            art[key] = ImageTexture.create_from_image(img)
    return art[key]

func graphic(parent, key, size, pos, angle):
    var mat = StandardMaterial3D.new()
    mat.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA_SCISSOR
    mat.alpha_scissor_threshold = .48
    mat.roughness = .53
    mat.albedo_texture = artwork(key)
    var item = MeshInstance3D.new()
    item.name = key
    item.mesh = QuadMesh.new()
    item.mesh.size = size
    item.position = pos
    item.rotation.x = angle
    item.material_override = mat
    parent.add_child(item)

func apply_to(car):
    name = "BabayFinish"
    set_process(false)
    var body = car.get_node("NivaBody")
    if body.has_node("BabayFront"): return
    if not wheel:
        wheel = build_wheel()
        nose = build_nose()
        var img = Image.create(128,128,false,Image.FORMAT_RGB8)
        var rng = RandomNumberGenerator.new()
        rng.seed = 2121
        for y in 128:
            for x in 128: img.set_pixel(x,y,Color(rng.randf(),rng.randf(),rng.randf()))
        img.generate_mipmaps()
        grain = ImageTexture.create_from_image(img)
    var pivots = []
    for part in car.find_children("*","MeshInstance3D",true,false):
        if part.name == "RoadWheelMesh":
            pivots.append(part.get_parent())
            part.mesh = wheel
            for i in wheel.get_surface_count():
                part.set_surface_override_material(i,null)
        elif part.name in ["NivaBody","NivaHood","NivaHatch"]:
            for i in part.mesh.get_surface_count():
                var slot = part.mesh.surface_get_material(i).resource_name
                if slot == "e6e5db__enamel":
                    var plate = ShaderMaterial.new()
                    plate.shader = preload("plate.gdshader")
                    plate.set_shader_parameter("lettering",artwork("plate"))
                    part.set_surface_override_material(i,plate)
                elif slot == "83988c__glass":
                    var glass = ShaderMaterial.new()
                    glass.shader = preload("windows.gdshader")
                    glass.set_shader_parameter("origin",part.position)
                    glass.set_shader_parameter("grain",grain)
                    marks.glass.append(glass)
                    part.set_surface_override_material(i,glass)
                elif slot == "NivaTrim":
                    coating(part,i,Color("28292c"),.21,.47)
                elif slot == "NivaEnamel":
                    coating(part,i,Color("a7192a"),.43,.32,true)
    var front = MeshInstance3D.new()
    front.name = "BabayFront"
    front.mesh = nose
    body.add_child(front)
    for i in nose.get_surface_count():
        var mat = nose.surface_get_material(i)
        coating(front,i,mat.albedo_color,mat.metallic,mat.roughness)
    var suspension = Suspension.new()
    suspension.name = "Suspension"
    add_child(suspension)
    suspension.mount(pivots)
    for key in ["FrontPlate","RearPlate"]:
        var plate = car.get_node(key)
        for label in plate.get_children(): label.visible = false
    graphic(car.get_node("NivaHatch"),"cat",Vector2(.208,.126),Vector3(.354,-.246,.192),-.60)
