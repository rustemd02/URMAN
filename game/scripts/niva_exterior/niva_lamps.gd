extends Node3D
# Existing beam nodes stay owned by VehicleController. This component owns
# the per-lens appearance and photometry, including a failed bulb on one side.
const SLOTS = ["NivaHeadlamps", "NivaOptics", "NivaTailLamps"]
const LENS = """
shader_type spatial;
#include "res://scripts/niva_exterior/crush.gdshaderinc"
#include "res://scripts/niva_exterior/mounts.gdshaderinc"
uniform sampler2D stamp : source_color, filter_linear_mipmap, repeat_enable;
uniform sampler2D fracture_map : filter_linear_mipmap,repeat_disable;
uniform int kind;
uniform vec4 power; // dipped/main, stop/tail, reverse, position
uniform vec2 repeaters;
uniform vec4 switches; // left blink, right blink, left damage, right damage
varying vec3 local;
varying float side;

void vertex() {
    side = step(0.,VERTEX.x);
    local = VERTEX;
    float sx=sign(local.x);
    vec3 anchor=vec3(.623*sx,.784,-1.736);
    if(kind==1)anchor=abs(local.x)>.79?vec3(.85*sx,.94,-1.516):vec3(.62*sx,.978,-1.69);
    if(kind==2)anchor=vec3(.434*sx,.71,1.874);
    lamp_mount(VERTEX,NORMAL,vec3(0.),anchor,1.);
}

// Moulded glass diffraction lines fade at the pixel frequency limit.
float rib(float t){
    return cos(t * 6.2831853) * (1.-smoothstep(.20,.83,fwidth(t)));
}
float lens_hash(vec2 p){
    vec3 q = fract(vec3(p.xyx)*vec3(.1031,.1030,.0973));
    q += dot(q,q.yzx+33.33);
    return fract((q.x+q.y)*q.z);
}
void fragment(){
    vec3 enamel = texture(stamp,UV).rgb;
    float x = abs(local.x);
    float lit = mix(switches.x,switches.y,side);
    float broken = mix(switches.z,switches.w,side);
    vec3 amber = vec3(1.,.254,.012);
    vec3 red = vec3(1.,.026,.007);
    vec3 tungsten = vec3(1.,.818,.547);
    vec2 p = vec2(x,local.y);
    vec3 pigment;
    vec3 glow;
    float lens;
    float ridge;
    float bevel;
    if(kind==0) {
        p = vec2(x-.623,local.y-.7835)/.070;
        float r = length(p);
        float centre = exp(-10.*dot(p,p));
        float facet = rib(p.x*7.+.125*step(.22,abs(p.y)));
        float fresnel_ring = rib(r*6.);
        ridge = .16*facet + .085*fresnel_ring + .08*rib(p.y*2.);
        float bowl = smoothstep(.07,.65,r)*(1.-smoothstep(.73,1.,r));
        bevel = 1.-smoothstep(.88,1.,r);
        float focal = exp(-28.*length(p+vec2(.17,-.16)));
        float cap = 1.-smoothstep(.115,.135,r);
        lens = clamp(.36+ridge+bowl*.21+focal*.35-.26*cap,.09,.94);
        pigment = mix(vec3(.065,.064,.057),vec3(.83,.86,.81)*lens,bevel);
        pigment = mix(pigment,enamel,.17);
        glow = tungsten*power.x*(.31+centre*.86+bowl*.44+ridge*.75)*bevel;
    } else {
        bool rear = kind==2;
        bool repeater = !rear && x>.79;
        if(repeater)broken=mix(repeaters.x,repeaters.y,side);
        float across = repeater ? local.z+1.516 : x-(rear?.430:.619);
        float hor = rear?.162:(repeater?.074:.115);
        float ver = rear?.055:(repeater?.018:.061);
        p = vec2(across/hor, (local.y-(rear?.710:(repeater?.940:.978)))/ver);
        bevel = 1.-smoothstep(.84,1.05,max(abs(p.x),abs(p.y)));
        ridge = .12*rib(across*190.)+.15*rib(local.y*188.);
        float divider = rear ? min(abs(x-.375),abs(x-.501)) : abs(x-.614);
        float seam = smoothstep(.0008,.0034,divider);
        bool turn = repeater || x>(rear?.501:.614);
        bool stop = rear && x<.375;
        vec3 hue = turn ? amber : (stop ? red : tungsten);
        float watts = turn ? lit*7.4 : (stop ? power.y : (rear ? power.z : power.w));
        float cell = turn ? (rear?.546:.671) : (rear ? (stop?.322:.438):.56);
        float q = repeater ? p.x : (x-cell)/.052;
        float hot = exp(-1.6*(q*q+p.y*p.y));
        lens = .42+hot*.33+ridge;
        pigment = mix(enamel,hue*lens,.69)*(.38+.62*bevel)*(.34+.66*seam);
        glow = hue*watts*lens*(.35+.65*hot)*bevel*seam;
    }
    ROUGHNESS = .18+.08*(1.-bevel);
    METALLIC = kind==0 ? .25 : .08;
    SPECULAR = .71;
    CLEARCOAT = .7;
    CLEARCOAT_ROUGHNESS = .12;
    if(broken>.5) {
        // Distinct off-centre holes, residual silver bowl and jagged lens islands.
        vec2 d = p - vec2(.23-.35*side,-.13);
        float radius=length(d);
        float a=atan(d.y,d.x);
        float scallop=.06*sin(12.*a+side)+.036*sin(29.*a-3.*side)+.079*sin(7.*a);
        // Flat indicator covers split from a corner and lose a section.
        // Leave the reflector visible through the broken edge of the bowl.
        float cut=kind==0 ? radius+scallop-.605 :
            p.x*(.61+side*.24)+.36*p.y+.23*sin(p.y*8.)+.069*sin(p.y*20.)-.065;
        float hole=1.-smoothstep(-.012,.011,cut);
        vec2 uv=vec2(.272,.498)+(kind==0?d:vec2(p.x-.71,p.y+.32))*vec2(.285,-.294);
        float split=smoothstep(.029,.36,texture(fracture_map,uv).r);
        float ragged=1.-smoothstep(.0,.033,abs(cut));
        if(kind==0 && hole>.5)discard;
        float metal=clamp(.11+.42*ridge+.16*cos(p.y*6.+p.x*3.)+.09*rib(p.x*3.1),.027,.47);
        vec3 backing=mix(vec3(.032,.024,.021),vec3(.39,.34,.23),metal);
        float edge=max(split,ragged);
        pigment=mix(pigment*.62+edge*vec3(.47,.52,.52),backing,hole);
        glow = vec3(0.);
        CLEARCOAT *= 1.-hole;
        ROUGHNESS = .32+.4*hole;
    }
    ALBEDO = pigment;
    EMISSION = max(vec3(0.),glow);
}
"""
static var glass_shader: Shader
var car: Node3D
var lenses: Array[ShaderMaterial] = []
var beams: Array[SpotLight3D] = []
var previous = -1
var rear_pool: OmniLight3D

func mount(root: Node3D,fracture):
    car = root
    name = "NivaOpticalSystem"
    var body = root.get_node("NivaBody")
    if not glass_shader:
        glass_shader = Shader.new()
        glass_shader.code = LENS
    for i in body.mesh.get_surface_count():
        var original = body.mesh.surface_get_material(i)
        var kind = SLOTS.find(str(original.resource_name))
        if kind < 0: continue
        var mat = ShaderMaterial.new()
        mat.shader = glass_shader
        mat.set_shader_parameter("stamp",original.albedo_texture)
        mat.set_shader_parameter("kind",kind)
        mat.set_shader_parameter("fracture_map",fracture)
        mat.resource_name = SLOTS[kind]
        body.set_surface_override_material(i,mat)
        lenses.append(mat)
    rear_pool = OmniLight3D.new()
    rear_pool.name = "TailSpill"
    rear_pool.position = Vector3(0,.64,2.095)
    rear_pool.omni_range = 1.65
    rear_pool.omni_attenuation = 1.6
    rear_pool.light_color = Color("ff3621")
    rear_pool.light_specular = .28
    rear_pool.shadow_enabled = false
    rear_pool.distance_fade_enabled = true
    rear_pool.distance_fade_begin = 9.
    rear_pool.distance_fade_length = 4.
    rear_pool.visible = false
    add_child(rear_pool)

func tick(_dt, state):
    if beams.is_empty():
        # VehicleVisualFactory creates the two SpotLight3D nodes after the body.
        var left = car.get_node_or_null("Headlight0")
        var right = car.get_node_or_null("Headlight1")
        if left and right:
            beams.append(left)
            beams.append(right)
            previous = -1
    var lamps = bool(state.get("lights",false))
    var high = lamps and bool(state.get("high",false))
    var braking = bool(state.get("braking",false))
    var reverse = bool(state.get("engine",false)) and (state.get("gear",0)<0 or state.get("speed",0.0)<-.16)
    var signal_code = int(state.get("signal",0)) if state.get("blink",false) else 0
    var failures = int(state.get("broken",0)) & 255
    var bits = int(lamps) + 2*int(high) + 4*int(braking) + 8*int(reverse) + 16*(signal_code+1) + 64*failures
    var changed = bits!=previous or bool(state.get("pose_dirty",false))
    previous = bits
    if changed:
        var watts = Vector4((17.0 if high else 8.6) if lamps else 0.,
            6.4 if braking else (.85 if lamps else 0.),4.7 if reverse else 0.,1.16 if lamps else 0.)
        for mat in lenses:
            var rear = mat.resource_name=="NivaTailLamps"
            var dead = failures >> 2 if rear else (failures>>4 if mat.resource_name=="NivaOptics" else failures)
            mat.set_shader_parameter("repeaters",Vector2(float((failures>>6)&1),float((failures>>7)&1)))
            var switches = Vector4(float(signal_code in [-1,2]),float(signal_code in [1,2]),float(dead&1),float((dead>>1)&1))
            mat.set_shader_parameter("power",watts)
            mat.set_shader_parameter("switches",switches)
        var rear_count = 2-((failures>>2)&1)-((failures>>3)&1)
        rear_pool.visible = (braking or lamps or reverse) and rear_count>0
        rear_pool.position.x = -.42 if failures&8 else (.42 if failures&4 else 0.)
        rear_pool.light_color = Color("ffe9c4") if reverse and not braking else Color("ff3621")
        rear_pool.light_energy = rear_count*(.79 if braking else (.43 if reverse else .085))
    # The existing C# cabin toggles the high beam on state transitions.
    # Reassert the aiming profile if that update came after our last tick.
    for i in beams.size():
        var beam = beams[i]
        var active = lamps and (failures & (1<<i))==0
        var energy = (22.0 if high else 10.5) if active else 0.
        if not changed and beam.visible==active and is_equal_approx(beam.light_energy,energy): continue
        var sign_x = -1. if i==0 else 1.
        var offset = state.get("lamp_l" if i==0 else "lamp_r",Vector3.ZERO)
        beam.position = Vector3(sign_x*.623,.784,-1.79)+offset
        beam.rotation_degrees = Vector3(-2.2 if high else -5.8,-sign_x*(1.3 if high else 3.8),0.)
        beam.light_color = Color("fff0d6") if high else Color("ffdeb0")
        beam.spot_range = 72. if high else 35.
        beam.spot_angle = 19.5 if high else 31.
        beam.spot_attenuation = 1.5 if high else 1.18
        beam.spot_angle_attenuation = 1.28 if high else .88
        beam.light_energy = energy
        beam.visible = active
