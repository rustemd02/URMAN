extends Node3D
# Mounted inside BabayFinish. VehicleController retains steering, pedal, tach,
# speedometer, radio, parking brake, high beam and mirror pendulum ownership.
var lid: Node3D
var shifter: Node3D
var range_sticks: Array[Node3D] = []
var signal_arm: Node3D
var wipe_arm: Node3D
var charm: Node3D
var left: Node3D
var right: Node3D
var hazard: Node3D
var axis_roll = 0.0
var axis_rate = 0.0
var phase = 0.0

var target_gear = 0
var shift = 1.0
var initial_gate = Vector3.ZERO
var finish = {}
var batches = {}
var trim: StandardMaterial3D

# Use local metre coordinates, so the weave continues across rounded edges.
const CLOTH = """
shader_type spatial;
#include "res://scripts/niva_exterior/crush.gdshaderinc"
uniform float plating;
uniform vec3 tint : source_color = vec3(1.);
uniform bool hard;
uniform sampler2D weave:source_color,repeat_enable,filter_linear_mipmap_anisotropic;
uniform bool padded;
uniform float span;
uniform float intensity;
varying vec3 p;
varying vec3 n;
void vertex(){
    p=VERTEX;
    n=NORMAL;
    vec3 anchor=vec3(sign(p.x)*max(0.,.84-abs(p.x))*step(.59,abs(p.x)),0.,0.);
    // Only the liners follow the pressing. The console, radio, seat rails
    // and instruments are fixed to cabin hard points inside the firewall.
    if(!padded && abs(p.x)>.59 && p.z>-.54 && p.y<1.17)
        warp_metal(VERTEX,NORMAL,anchor);
}
void fragment(){
    vec3 w=pow(abs(normalize(n)),vec3(6.));
    w/=max(dot(w,vec3(1.)),.001);
    vec3 sample_color=texture(weave,p.zy/span).rgb*w.x
                     +texture(weave,p.xz/span).rgb*w.y
                     +texture(weave,p.xy/span).rgb*w.z;
    float valley=0.;
    float edging=0.;
    if (padded){
        float x=abs(p.x)-.4;
        bool front=abs(x)<.182 && p.z<.64 && p.y>.71 && p.y<1.28;
        if(front && abs(n.x)<.55){
            float d=abs(fract(x/.059+.5)-.5);
            valley=1.-smoothstep(.007,.067,d);
            float guide=abs(abs(x)-.163);
            float run=(p.y+p.z)*172.;
            edging=(1.-smoothstep(.00024,.0011,guide))*smoothstep(.15,.55,fract(run));
            edging*=1.-smoothstep(.7,1.3,fwidth(run));
        }
    }
    if(!padded && abs(p.x)>.67 && p.z>-.53 && abs(n.x)>.7){
        vec2 point=vec2(p.z+.026,p.y-.813);
        vec2 q=abs(point)-vec2(.457,.236);
        float piping=abs(length(max(q,0.))+min(max(q.x,q.y),0.)-.021);
        valley=1.-smoothstep(.0008,.0032,piping);
        valley+=.7*(1.-smoothstep(.0005,.0027,abs(piping-.005)));
        sample_color*=1.-.41*smoothstep(.86,.95,abs(point.y)*3.9);
    }
    ALBEDO=mix(sample_color*intensity*(1.-.32*valley),vec3(.45,.37,.25),edging*.72);
    ROUGHNESS=padded ? .89 : .58;
    SPECULAR=padded ? .18 : .36;
    if(hard) {
        ALBEDO = tint*(.78+min(.45,sample_color.r*3.));
        METALLIC = plating;
        ROUGHNESS = .48-.19*plating;
        SPECULAR = .54;
    }
    if(padded){ RIM=.21; RIM_TINT=.69; }
    float grain=dot(sample_color,vec3(.3,.55,.15))-.055*valley;
    vec2 jitter=clamp(vec2(dFdx(grain),dFdy(grain))*1.6,vec2(-.085),vec2(.085));
    NORMAL=normalize(NORMAL+vec3(jitter,0.));
}
"""

func surface(code: String, metal = 0.0, roughness = .65):
    if not finish.has(code):
        var mat = StandardMaterial3D.new()
        mat.albedo_color = Color(code)
        mat.metallic = metal
        mat.roughness = roughness
        finish[code] = mat
    return finish[code]

func upholstery(shader, tex, soft, span, energy):
    var m = ShaderMaterial.new()
    m.shader = shader
    m.set_shader_parameter("weave",tex)
    m.set_shader_parameter("padded",soft)
    m.set_shader_parameter("span",span)
    m.set_shader_parameter("intensity",energy)
    return m

func pivot(label, point):
    var node = Node3D.new()
    node.name = label
    node.position = point
    add_child(node)
    return node

func shape(mat, mesh, point, axes = Basis.IDENTITY):
    if not batches.has(mat): batches[mat] = SurfaceTool.new()
    batches[mat].append_from(mesh,0,Transform3D(axes,point))

func slab(mat, at, size, axes = Basis.IDENTITY):
    var cube = BoxMesh.new()
    cube.size = size
    shape(mat,cube,at,axes)

func stud(mat, at, radius, length, axes = Basis.IDENTITY):
    var cylinder = CylinderMesh.new()
    cylinder.radial_segments = 20
    cylinder.rings = 0
    cylinder.top_radius = radius
    cylinder.bottom_radius = radius
    cylinder.height = length
    shape(mat,cylinder,at,axes)

func bake(parent):
    var mesh = ArrayMesh.new()
    for mat in batches:
        var st = batches[mat]
        st.set_material(mat)
        st.commit(mesh)
    batches.clear()
    var piece = MeshInstance3D.new()
    piece.name = "Fittings"
    piece.mesh = mesh
    piece.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
    piece.visibility_range_end = 10.0
    piece.visibility_range_end_margin = 1.5
    parent.add_child(piece)

func glovebox():
    var black = surface("171a19")
    var felt = surface("393a31")
    var hinge = surface("8b8b7b",.73,.34)
    # Lined recess, with a folded paper road map under a cloth sleeve.
    slab(black,Vector3(.495,.95,-.565),Vector3(.342,.106,.007))
    slab(felt,Vector3(.495,.903,-.48),Vector3(.342,.006,.160))
    for side in [-1,1]:
        slab(felt,Vector3(.495+side*.168,.95,-.48),Vector3(.005,.096,.16))
        stud(hinge,Vector3(.495+side*.12,.902,-.4),.004,.048,Basis(Vector3.BACK,PI/2))
    slab(surface("71432e"),Vector3(.446,.915,-.486),Vector3(.19,.018,.116))
    for j in 4:
        slab(surface("d5c7a2"),Vector3(.453,.925+j*.0022,-.478+j*.002),Vector3(.17,.0019,.093))
    slab(felt,Vector3(.594,.925,-.49),Vector3(.067,.038,.105))
    bake(self)
    lid = pivot("GloveboxLid",Vector3(.495,.901,-.398))
    slab(trim,Vector3(0,.049,0),Vector3(.339,.095,.009))
    slab(black,Vector3(0,.048,-.006),Vector3(.325,.084,.004))
    slab(hinge,Vector3(0,.071,.005),Vector3(.066,.016,.004))
    slab(black,Vector3(0,.070,.008),Vector3(.058,.011,.003))
    slab(hinge,Vector3(0,.074,.011),Vector3(.053,.003,.006))
    stud(hinge,Vector3(0,.049,.006),.008,.005,Basis(Vector3.RIGHT,PI/2))
    slab(black,Vector3(0,.049,.009),Vector3(.002,.009,.001))
    bake(lid)

func stick(label, anchor, size):
    var boot = surface("161918")
    var steel = surface("8b8b7b",.73,.34)
    var stick_root = pivot(label,anchor)
    stud(boot,anchor,.051*size,.016)
    bake(self)
    for k in 6:
        stud(boot,Vector3(0,.009+k*.008,0)*size,(.048-.005*k)*size,.006*size)
        stud(surface("272a28"),Vector3(0,.013+k*.008,0)*size,(.043-.005*k)*size,.005*size)
    stud(steel,Vector3(0,.13,0)*size,.009*size,.18*size)
    stud(boot,Vector3(0,.196,0)*size,.013*size,.023*size)
    var knob = SphereMesh.new()
    knob.radius = .027*size
    knob.height = .055*size
    knob.radial_segments = 18
    knob.rings = 9
    shape(surface("272a28"),knob,Vector3(0,.229,0)*size)
    stud(steel,Vector3(0,.251,0)*size,.018*size,.004*size)
    stud(boot,Vector3(0,.254,0)*size,.016*size,.005*size)
    if size == 1.0:
        var ivory = surface("d5c7a2")
        slab(ivory,Vector3(0,.2568,0),Vector3(.018,.0007,.0013))
        for x in [-.009,0,.009]:
            slab(ivory,Vector3(x,.2568,0),Vector3(.0013,.0007,.018))
    bake(stick_root)
    return stick_root

func column(side):
    var stalk = pivot("SignalStalk" if side<0 else "WiperStalk",Vector3(-.4,1.048,-.257))
    var rot = Basis(Vector3.BACK,PI/2)
    stud(surface("171a19"),Vector3(side*.096,0,0),.006,.143,rot)
    stud(surface("272a28"),Vector3(side*.161,0,0),.012,.050,rot)
    for i in 4: stud(trim,Vector3(side*(.168+.004*i),0,0),.013,.002,rot)
    stud(surface("8b8b7b",.73,.34),Vector3(side*.142,0,0),.0124,.002,rot)
    bake(stalk)
    return stalk

func warning_arrow(side):
    var node = pivot("LeftTell" if side<0 else "RightTell",Vector3(-.44+.012*side,1.127,-.395))
    var jade = surface("68ed97")
    jade.emission_enabled = true
    jade.emission = jade.albedo_color
    jade.emission_energy_multiplier = 1.25
    slab(jade,Vector3.ZERO,Vector3(.012,.003,.0015))
    for d in [-1,1]:
        slab(jade,Vector3(.003*side,.0023*d,0),Vector3(.008,.0025,.0015),Basis(Vector3.BACK,-.76*d*side))
    bake(node)
    node.visible = false
    return node

func dash():
    var steel = surface("8b8b7b",.73,.34)
    var dark = surface("171a19")
    # The factory switch bank is left of the radio, away from the work lamp.
    slab(dark,Vector3(-.117,.958,-.394),Vector3(.123,.047,.016))
    for x in [-.160,-.131,-.102]:
        slab(trim,Vector3(x,.958,-.381),Vector3(.022,.037,.014),Basis(Vector3.RIGHT,.15))
        slab(steel,Vector3(x,.970,-.372),Vector3(.010,.002,.001))
    bake(self)
    hazard = pivot("HazardRocker",Vector3(-.073,.958,-.382))
    slab(surface("a52323"),Vector3.ZERO,Vector3(.022,.037,.014))
    for d in [-1,1]:
        slab(surface("d5c7a2"),Vector3(.003*d,.001,.0075),Vector3(.0011,.013,.001),Basis(Vector3.BACK,.49*d))
    slab(surface("d5c7a2"),Vector3(0,-.005,.0075),Vector3(.013,.001,.001))
    bake(hazard)
    left = warning_arrow(-1)
    right = warning_arrow(1)

func mount(car, fabric_texture, vinyl_texture):
    var interior = car.get_node("NivaInterior")
    var shader = Shader.new()
    shader.code = CLOTH
    var seats = upholstery(shader,fabric_texture,true,.39,1.28)
    var fascia = upholstery(shader,vinyl_texture,false,.32,1.14)
    var panels = upholstery(shader,vinyl_texture,false,.44,1.55)
    var hardware = {}
    for code in ["14161a","abaea4","25272a"]:
        var mat=upholstery(shader,vinyl_texture,false,.38,1.)
        mat.set_shader_parameter("tint",Color(code))
        mat.set_shader_parameter("hard",true)
        mat.set_shader_parameter("plating",.74 if code=="abaea4" else .05)
        hardware[code]=mat
    for index in interior.mesh.get_surface_count():
        var token = interior.mesh.surface_get_name(index)
        match token:
            "9a8562|sheepskin","5a5046|cloth": interior.set_surface_override_material(index,seats)
            "262826|plastic": interior.set_surface_override_material(index,fascia)
            "302f2b|vinyl","3a3833|vinyl","2c2d30|vinyl": interior.set_surface_override_material(index,panels)
            "14161a|vinyl","abaea4|metal","25272a|vinyl":
                interior.set_surface_override_material(index,hardware[token.left(6)])
    trim = surface("343734")
    glovebox()
    dash()
    signal_arm = column(-1)
    wipe_arm = column(1)
    shifter = stick("Gearshift",Vector3(.015,.63,-.19),1.)
    range_sticks.append(stick("LowRange",Vector3(-.070,.63,.02),.62))
    range_sticks.append(stick("CentreLock",Vector3(.075,.63,.02),.62))
    charm = car.get_node_or_null("MirrorCharm/MirrorCharmMesh")
    tick(0.,{})

func gate(number):
    if number==0: return Vector3(.155,0,0)
    var fore = number>0 and number%2==1
    var lane = 1 if number<0 or number>=5 else (-1 if number<=2 else 0)
    return Vector3(-.036 if fore else .318,0,-.142*lane)

func tick(dt, state):
    var delta = clampf(dt,0.,.05)
    var next_gear = int(state.get("gear",0))
    if next_gear!=target_gear:
        target_gear = next_gear
        initial_gate = shifter.rotation
        shift = 0.0
    shift = minf(1.,shift+delta/.16)
    var mid = gate(0)
    var dest = gate(target_gear)
    var pose = initial_gate.lerp(Vector3(mid.x,0,initial_gate.z),smoothstep(0.,.34,shift))
    pose.z = lerpf(initial_gate.z,dest.z,smoothstep(.32,.68,shift))
    pose.x = lerpf(pose.x,dest.x,smoothstep(.66,1.,shift))
    var rpm = float(state.get("rpm",0))
    var shock = clampf(state.get("shock",0.),0.,1.)
    phase = fmod(phase+delta*(53.+rpm*.023),TAU)
    var tremor = (.008 if state.get("engine",false) else 0.)+.046*shock
    shifter.rotation = pose+Vector3(sin(phase),0,cos(phase))*tremor
    for i in 2:
        range_sticks[i].rotation = Vector3(.18+.089*i+cos(phase+i)*tremor,0,sin(phase+i)*tremor*.8)
    var direction = int(state.get("signal",0))
    left.visible = state.get("blink",false) and direction in [-1,2]
    right.visible = state.get("blink",false) and direction in [1,2]
    var travel = 1.-exp(-delta*22.)
    signal_arm.rotation.z = lerpf(signal_arm.rotation.z,(.135*direction if direction!=2 else 0.),travel)
    signal_arm.rotation.y = lerpf(signal_arm.rotation.y,.12 if state.get("high",false) else 0.,travel)
    wipe_arm.rotation.z = lerpf(wipe_arm.rotation.z,-.14 if state.get("wipers",false) else 0.,travel)
    hazard.rotation.x = lerpf(hazard.rotation.x,-.20 if direction==2 else .15,travel)
    lid.rotation.x = move_toward(lid.rotation.x,1.47 if state.get("glove",false) else 0.,delta*3.1)
    # The original measured mirror pendulum supplies pitch and roll. Only twist
    # the existing pendant mesh a little on its own cord after an impact.
    if charm:
        axis_rate += delta*(shock*14.-axis_roll*35.-axis_rate*3.9)
        axis_roll = clampf(axis_roll+axis_rate*delta,-.30,.30)
        charm.rotation.y = axis_roll
