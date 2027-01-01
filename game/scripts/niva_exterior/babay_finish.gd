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
    b.subdivide_height=clampi(int(size.y/.05),0,8)
    b.subdivide_width=clampi(int(size.x/.052),0,32)
    b.subdivide_depth=clampi(int(size.z/.082),0,20)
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

# Spun reflector behind each headlamp. A fractured lens opens onto the
# actual concave shell rather than replacing the entire lamp with a decal.
func bowl(side):
    var tool=SurfaceTool.new()
    tool.begin(Mesh.PRIMITIVE_TRIANGLES)
    var center=Vector3(.623*side,.784,-1.723)
    var radii=[0.,.008,.009,.017,.032,.048,.061,.071]
    var depth=[-.017,-.014,.0,-.001,-.004,-.009,-.017,-.022]
    for j in radii.size()-1:
        for i in 32:
            for v in [0,1,2,2,1,3]:
                var r=j+(v&1)
                var angle=(i+(v>>1))*TAU/32.
                var offset=Vector3(cos(angle)*radii[r],sin(angle)*radii[r],depth[r])
                tool.set_normal(Vector3(-offset.x*10.,-offset.y*10.,-1.).normalized())
                tool.add_vertex(offset+center)
    add("393a39",tool.commit(),Vector3.ZERO)

func build_nose():
    # Fixed rubber seal under the opening bonnet, behind the turn lenses.
    box(BLACK,Vector3(0,.977,-1.674),Vector3(1.005,.014,.026))
    box("961928",Vector3(0,.971,-1.695),Vector3(.999,.022,.031))
    box(BLACK,Vector3(0,.783,-1.699),Vector3(1.424,.187,.025))
    # Segmented grille and heat exchanger use independent attachments.
    box("171a1c",Vector3(0,.783,-1.766),Vector3(1.075,.175,.019))
    for s in [-1,1]:
        box(BLACK,Vector3(s*0.534,0.783,-1.781),Vector3(0.014,0.175,0.03))
        box(BLACK,Vector3(s*0.619,0.783,-1.711),Vector3(0.178,0.178,0.012))
        bowl(s)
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

# The kinematic hull stops on contact. Spend part of the closing distance
# in panel compression and rebound. The driver's eye follows the same travel.
var travel = Vector3.ZERO
var rebound_time = 1.
func follow_through(dt: float):
    if rebound_time>=.56: return Vector3.ZERO
    rebound_time+=minf(dt,.05)
    var advance=1.-pow(maxf(0.,1.-rebound_time/.106),2.1)
    var release=1.-smoothstep(.096,.43,rebound_time)
    return travel*advance*release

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
        if count==0: continue
        var position_at_hit=to_local(point/count)
        if contact(position_at_hit,strength,local):
            changed = true
            if strength>1.3 and rebound_time>.32:
                var axial=absf(position_at_hit.z-.05)>absf(position_at_hit.x)*2.12
                var normal=Vector3(0,0,signf(position_at_hit.z)) if axial else Vector3(signf(position_at_hit.x),0,0)
                var room=(.167 if normal.z<0. else .096) if axial else .05
                var crush=(.243 if axial else .095)*smoothstep(2.,12.5,strength)
                travel=normal*(room*smoothstep(1.3,6.2,strength)+crush)
                rebound_time=0.
    return changed

func capture_wear():
    return "" if marks.events.is_empty() else Marshalls.raw_to_base64(marks.events)

func restore_wear(data: String):
    marks.restore(data)
    rebound_time=1.
    travel=Vector3.ZERO
    fracture_mask = 0
    fracture_phase = 1.
    for glass in marks.glass:
        glass.set_shader_parameter("fracture_phase",1.)
        glass.set_shader_parameter("fracture_mask",0)
    if debris: debris.visible=false
    impact_timer=0.
    last_point=Vector3.INF
    last_strength=0.
    marks.last=Vector3.INF
    reloading=true
    pending=true
    state.shock=0.
    set_dirt(0.)
    wash_seconds=0.
    wipe=0.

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
        pending=true
        return true
    return false

func contact(p: Vector3, speed: float, velocity: Vector3):
    if not p.is_finite() or not velocity.is_finite() or not is_finite(speed): return false
    if p.distance_to(last_point)<.085 and impact_timer>.0 and speed<last_strength+.5: return false
    if impact_timer<=0.: marks.last=Vector3.INF
    var before=marks.broken
    var prior=marks.panes.duplicate()
    if not stamp(p,speed,velocity): return false
    var mask = 0
    for i in 6:
        if marks.panes[i].z>prior[i].z: mask |= 1<<i
    if mask:
        fracture_mask=mask
        fracture_phase=0.
        for glass in marks.glass: glass.set_shader_parameter("fracture_mask",mask)
    last_point=p
    last_strength=speed
    impact_timer=.24
    pending=true
    reloading=false
    scatter(p,speed,velocity.x if absf(p.z-.05)>absf(p.x)*2.12 else velocity.z,before,prior)
    return true

func stamp(p: Vector3, speed: float, velocity: Vector3):
    var end = abs(p.z-.05)>abs(p.x)*2.12
    # The chassis hit box reaches below the sill and outside the painted corners.
    if p.y>1.17 and speed>1.8:
        if absf(p.z-.05)>absf(p.x)*2.12:
            if p.z<0 and speed>5.:
                marks.apply(Vector3(clampf(p.x,-.787,.787),1.01,-1.79),speed*.77,velocity.x)
        var high=p.y>1.565
        if high:
            return marks.apply(Vector3(clampf(p.x,-.72,.72),1.607,clampf(p.z,-.29,1.45)),speed,0.)
        return glass_impact(p,speed)
    if end:
        p.x = clampf(p.x,-.787,.787)
        p.z = -1.79 if p.z<0. else 1.93
        p.y = clampf(p.y,.523,1.00)
        if p.y > .86 and p.z < 0: p.y = .904
    else:
        p.x = signf(p.x)*.85
        p.z = clampf(p.z,-1.70,1.78)
        p.y = clampf(p.y,.448,1.055)
        if absf(p.z+1.18)<.35 or absf(p.z-1.10)<.35:
            p.y = maxf(p.y,.806)
    var changed = marks.apply(p,speed,velocity.x if end else velocity.z)
    return changed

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
    var slot=str(part.mesh.surface_get_material(i).resource_name)
    if slot=="NivaTrim" and part.name=="NivaBody": gear_damage.mirrors=mat
    if slot in ["141614__rubber","5b5f57__metal"]:
        mat.set_shader_parameter("mounting",1)
    if part.name=="BabayFront" or (part.name=="NivaBody" and slot=="NivaTrim"):
        mat.set_shader_parameter("mounting",2)
    if enamel and part.name=="NivaHood":
        sheet_material=mat
        mat.set_shader_parameter("winter_hood",bool(part.get_meta("urmanWinterHood",false)))
    marks.materials.append(mat)
    part.set_surface_override_material(i,mat)

func artwork(key):
    if not art.has(key):
        var path = DIR+key+(".jpg" if key in ["fabric","vinyl"] else ".png")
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

var pending_wheel: ArrayMesh
var pivots := []
var suspension: Suspension

func apply_to(car):
    for step in begin_finish(car):
        call(step, car)

func begin_finish(car) -> PackedStringArray:
    name = "BabayFinish"
    # The detached car may be freed between any two steps. Parent every
    # preallocated node now, in its original order, before yielding to C#.
    if not suspension:
        set_process(false)
        suspension = Suspension.new()
        suspension.name = "Suspension"
        add_child(suspension)
        add_child(grille)
        add_child(cabin)
        add_child(dash)
        add_child(lamps)
        add_child(sound)
        add_child(debris)
    if car.get_node("NivaBody").has_node("BabayFront"):
        return PackedStringArray()
    return PackedStringArray([
        "wheel_geometry", "front_geometry", "body_materials", "front_materials",
        "suspension_and_plates", "cabin_trim", "instrument_panel", "optics", "bind_body"
    ])

func wheel_geometry(_car):
    if not wheel:
        pending_wheel = build_wheel()

func front_geometry(_car):
    # Another build may have populated the cache since wheel_geometry.
    # Publish the wheel sentinel only when all three resources are ready.
    if not wheel:
        var front = build_nose()
        var img = Image.create(128,128,false,Image.FORMAT_RGB8)
        var rng = RandomNumberGenerator.new()
        rng.seed = 2121
        for y in 128:
            for x in 128: img.set_pixel(x,y,Color(rng.randf(),rng.randf(),rng.randf()))
        img.generate_mipmaps()
        grain = ImageTexture.create_from_image(img)
        nose = front
        wheel = pending_wheel
    pending_wheel = null

func body_materials(car):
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
                elif slot in ["NivaHeadlamps","NivaTailLamps","NivaOptics"]:
                    continue
                elif slot == "NivaMechanical":
                    var base=part.mesh.surface_get_material(i)
                    var inside=ShaderMaterial.new()
                    inside.shader=preload("mechanical.gdshader")
                    inside.set_shader_parameter("origin",part.position)
                    inside.set_shader_parameter("baked",base.albedo_texture)
                    inside.set_shader_parameter("tint",base.albedo_color)
                    inside.set_shader_parameter("finish",.63)
                    inside.set_shader_parameter("metal",.35)
                    part.set_surface_override_material(i,inside)
                elif slot == "NivaTrim":
                    coating(part,i,Color("28292c"),.21,.47)
                elif slot == "NivaEnamel":
                    coating(part,i,Color("a7192a"),.43,.32,true)
                elif "__" in slot and slot.get_slice("__",0).length()==6:
                    coating(part,i,Color(slot.get_slice("__",0)),.36,.41)

func front_materials(car):
    var body = car.get_node("NivaBody")
    var front = MeshInstance3D.new()
    front.name = "BabayFront"
    front.mesh = nose
    body.add_child(front)
    for i in nose.get_surface_count():
        var mat = nose.surface_get_material(i)
        if mat.albedo_color.is_equal_approx(Color("393a39")):
            var reflector=ShaderMaterial.new()
            reflector.shader=preload("reflector.gdshader")
            front.set_surface_override_material(i,reflector)
        elif mat.albedo_color.is_equal_approx(Color("171a1c")):
            var core=ShaderMaterial.new()
            core.shader=preload("radiator.gdshader")
            front.set_surface_override_material(i,core)
        else:
            coating(front,i,mat.albedo_color,mat.metallic,mat.roughness)

func suspension_and_plates(car):
    suspension.mount(pivots)
    gear_damage.mount(car,pivots,suspension)
    pivots = []
    for key in ["FrontPlate","RearPlate"]:
        var plate = car.get_node(key)
        for label in plate.get_children(): label.visible = false
    graphic(car.get_node("NivaHatch"),"cat",Vector2(.208,.126),Vector3(.354,-.246,.192),-.60)

const Lamps = preload("niva_lamps.gd")
const AudioLayer = preload("niva_audio.gd")
const Cabin = preload("niva_cabin.gd")
const Shards = preload("shards.gd")
var cabin = Cabin.new()
var lamps = Lamps.new()
var sound = AudioLayer.new()
var debris = Shards.new()
var field
var deformable = []
var gear_damage=preload("running_gear.gd").new()
var grille=preload("breakaway.gd").new()
var sheet: Texture2D
var sheet_material: ShaderMaterial
var shape: Texture3D
var phase = 1.
var dash = preload("early_dash.gd").new()
var fracture_phase = 1.
var fracture_mask = 0
var wash_from = .0
var pending = false
var reloading = false
var state = {"engine":false,"winter":true,"speed":0.0,"gear":0,"signal":0,"shock":0.0,"broken":0}
var blink_time = 0.
var wash_seconds = 0.
var grime = 0.
var last_mud = -1.
var last_wet = -1.
var fog = .0
var wipe = .0
var wipe_clock = .0
var last_climate = Vector4.INF
var overlay
var impact_timer = 0.
var last_point = Vector3.INF
var last_strength = 0.

func set_dirt(value):
    grime = clampf(value,0.,1.)
    last_mud = -1.

func dirt_amount(): return grime

func needs_wash():
    return grime>.028 and wash_seconds<=0.

func wash_body():
    wash_from = grime
    wash_seconds = 2.45
    set_dirt(0.)
    fog = .0
    wipe = 1.

func drive(dt,engine,speed,rpm,gear,braking,occupied,throttle,steering,high,lights,indicators,glove,winter,wipers,washer,horn,slip):
    state.engine=engine
    state.speed=speed
    state.rpm=rpm
    state.gear=gear
    state.braking=braking
    state.occupied=occupied
    state.throttle=throttle
    state.steering=steering
    state.high=high
    state.lights=lights
    if state.signal!=indicators: blink_time=0.
    state.signal=indicators
    state.glove=glove
    if state.winter != winter and sheet_material:
        sheet_material.set_shader_parameter("winter_hood",winter)
    state.winter=winter
    state.wipers=wipers or washer
    state.horn=horn
    state.slip=slip
    state.wash=washer or wash_seconds>1.8
    if wash_seconds<=0 and absf(speed)>.08:
        grime=minf(1.,grime+absf(speed)*dt*(.00085 if winter else .0012)*(1.+2.5*absf(slip)))
    state.blink=blink_time<.37
    return follow_through(dt)

func apply_weather(dt):
    var winter = state.winter
    var wipers = state.get("wipers",false)
    if wash_seconds>0: wash_seconds=maxf(0.,wash_seconds-dt)
    var wet = minf(1.,wash_seconds)
    var effective = maxf(grime,wash_from*smoothstep(.45,2.45,wash_seconds))
    if absf(effective-last_mud)>.004 or wet!=last_wet or (effective==0. and last_mud>0.):
        last_mud=effective
        last_wet=wet
        for mat in marks.materials:
            mat.set_shader_parameter("mud",effective)
            mat.set_shader_parameter("wet",wet)
    if not overlay:
        overlay=get_parent().find_child("WindscreenSnow",true,false)
    if overlay: overlay.visible=winter
    var target = (.31 if state.get("occupied",false) else .16) if winter else 0.
    if state.engine: target *= .46
    fog=move_toward(fog,target,.026*dt)
    if wipers:
        wipe_clock=fmod(wipe_clock+dt,1.45)
        wipe=maxf(wipe,.5-.5*cos(TAU*wipe_clock/1.45))
    else:
        wipe_clock=0.
        wipe=move_toward(wipe,0.,dt*.026)
    var climate=Vector4(fog,effective,wipe,1. if state.get("wash",false) else 0.)
    if climate.distance_squared_to(last_climate)>.00001:
        last_climate=climate
        for mat in marks.glass: mat.set_shader_parameter("climate",climate)

func buckle():
    marks.dirty_shape=false
    var old=shape
    shape=field.Rebuild(marks.events)
    phase=1. if reloading or not shape else 0.
    grille.solve(field,phase>=1.)
    if sheet_material:
        sheet_material.set_shader_parameter("hood_before",sheet if not reloading else null)
        sheet=field.Sheet()
        sheet_material.set_shader_parameter("hood_next",sheet)
    for shader in deformable:
        shader.set_shader_parameter("crush_now",shape)
        shader.set_shader_parameter("crush_last",old if not reloading else null)
        shader.set_shader_parameter("prior_shape",not reloading and old!=null)
        shader.set_shader_parameter("crush_phase",phase if shape else -1.)
    state.lamp_l=field.Displacement(Vector3(-.623,.784,-1.79))
    state.lamp_r=field.Displacement(Vector3(.623,.784,-1.79))
    state.pose_dirty=true

func _process(dt):
    if not field: return
    var delta = minf(.05,dt)
    impact_timer=maxf(0.,impact_timer-delta)
    if pending:
        pending=false
        marks.flush()
        gear_damage.solve(marks.events,reloading)
        if marks.dirty_shape: buckle()
        reloading=false
        state.broken=marks.broken
        var decal=get_parent().get_node("NivaHatch/cat")
        decal.visible=marks.panes[1].z<.68
    if fracture_phase<1.:
        fracture_phase=minf(1.,fracture_phase+delta/.215)
        for glass in marks.glass: glass.set_shader_parameter("fracture_phase",fracture_phase)
    if shape and phase<1.:
        phase=minf(1.,phase+delta/.118)
        var s=1.-pow(1.-phase,3.)+.065*sin(PI*phase)
        grille.pose(s)
        for shader in deformable: shader.set_shader_parameter("crush_phase",s)
    gear_damage.tick(delta,1.-pow(1.-phase,3.))
    state.shock=move_toward(state.shock,0.,delta*2.7)
    blink_time=fmod(blink_time+delta,.77)
    state.blink=blink_time<.37
    apply_weather(delta)
    lamps.tick(delta,state)
    state.pose_dirty=false
    cabin.tick(delta,state)
    dash.tick(delta,state)
    sound.tick(delta,state)

func scatter(p, speed, slide, old_broken, old_glass):
    var end=absf(p.z-.05)>absf(p.x)*2.12
    var normal=Vector3(0,0,signf(p.z)) if end else Vector3(signf(p.x),0,0)
    var point=p
    if end: point.z=1.94 if p.z>0 else -1.82
    else: point.x=signf(p.x)*.86
    var shatter=old_broken!=marks.broken
    for i in 6:
        if marks.panes[i].z>.38 and marks.panes[i].z>old_glass[i].z:
            shatter=true
            if i>=2 or p.y>1.17:
                var centre=marks.panes[i]
                if i>=2:
                    normal=Vector3(-1 if i%2==0 else 1,0,0)
                    point=Vector3(normal.x*.77,centre.y,centre.x)
                break
    state.shock=maxf(state.shock,minf(speed/9.,1.))
    sound.impact(speed,slide,shatter)
    if is_inside_tree() and speed>2.4:
        debris.visible=true
        debris.burst(to_global(point),global_basis*normal,speed,global_position.y,shatter)

func cabin_trim(car):
    field=car.get_node("CrushField")
    grille.mount()
    cabin.mount(car,artwork("fabric"),artwork("vinyl"))

func instrument_panel(car):
    dash.mount(car,cabin,artwork("vinyl"))

func optics(car):
    lamps.mount(car,artwork("fracture"))

func bind_body(car):
    sound.mount(car)
    for node in ["NivaBody","NivaBody/BabayFront","NivaHood","NivaHatch","NivaInterior"]:
        var part=car.get_node(node)
        for i in part.mesh.get_surface_count():
            var mat=part.get_active_material(i)
            if mat is ShaderMaterial and "crush.gdshaderinc" in mat.shader.code and not deformable.has(mat):
                deformable.append(mat)
    for item in car.find_children("*","MeshInstance3D",true,false):
        var mesh=item.mesh
        if mesh and not mesh.has_meta("expectedTriangleCorners"):
            var corners=0
            for i in mesh.get_surface_count():
                if mesh is ArrayMesh:
                    var count=mesh.surface_get_array_index_len(i)
                    corners+=count if count else mesh.surface_get_array_len(i)
                else:
                    var arrays=mesh.surface_get_arrays(i)
                    corners+=arrays[Mesh.ARRAY_INDEX].size() if arrays[Mesh.ARRAY_INDEX]!=null else arrays[Mesh.ARRAY_VERTEX].size()
            mesh.set_meta("expectedTriangleCorners",corners)
            mesh.set_meta("manualTriangleCorners",0)
    set_process(true)
