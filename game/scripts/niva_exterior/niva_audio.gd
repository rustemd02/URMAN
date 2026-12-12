extends Node3D
# VehicleMechanicalAudio owns combustion, VehicleCabinAudio owns ventilation,
# VehicleImmersionDetails owns both exhaust emitters and post-shutdown ticks.
# This layer adds load, rolling friction, resonant impacts and cockpit actions.
const RATE = 16000
const PIPE = Vector3(-.419,.390,2.014)
const DASH = Vector3(-.28,1.03,-.39)
const FLOOR = Vector3(0,.37,0)
const LENGTH = {"metal":.64,"glass":.81,"scuff":.32,"bush":.23,"lever":.15,
    "relay":.058,"swish":.32,"induction":.5,"tread":.67,"slip":.5,"wash":.78,"horn":.5}
const LOOPS = ["induction","tread","slip","horn"]
static var sounds = {}
static var plume: QuadMesh
var vehicle: Node3D
var voices = {}
var idle: CPUParticles3D
var cold: CPUParticles3D
var preview: CPUParticles3D
var generation = 0
var prior = false
var previous_gear = 0
var previous_glove = false
var previous_lights = 0
var previous_blink = false
var previous_wash = false
var old_height = 0.0
var bounce_delay = 0.0
var impact_delay = 0.0
var swipe_delay = 0.0
var last_force = 0.0
var runtime = 0.0
var mixed_load = 0.0
var tail = 0.0
var enabled = false
var rng = RandomNumberGenerator.new()

# Short mono clips are shared by all presentations. Bake once, never at mix rate.
static func clip(key: String) -> AudioStreamWAV:
    if sounds.has(key): return sounds[key]
    var count = roundi(LENGTH[key]*RATE)
    var bytes = PackedByteArray()
    bytes.resize(count*2)
    var random = RandomNumberGenerator.new()
    random.seed = 2121
    var low = 0.0
    var band = 0.0
    var struck = 0.0
    var frequency = 0.0
    var onset = 0
    var loop = key in LOOPS
    for i in count:
        var t = float(i)/RATE
        var f = t*TAU
        var x = float(i)/count
        var n = random.randf_range(-1,1)
        low += .056*(n-low)
        band += .48*(n-band)
        var sample = 0.0
        match key:
            "metal":
                # Initial fold, lower body modes and staggered sheet chatter.
                if i>=onset:
                    struck = exp(-t*5.2)
                    onset = i+random.randi_range(95,740)
                sample = .55*sin(f*(87-51*t))*exp(-t*9)+.32*sin(f*173)*exp(-t*16)
                sample += (.58*low+.49*band+.17*n+.16*sin(f*471))*struck
                struck *= .988
                sample += (.09*sin(f*393)+.07*sin(f*588))*exp(-t*6.4)
            "glass":
                if i>=onset:
                    frequency = random.randf_range(1550,5100)
                    struck = random.randf_range(.27,.65)*exp(-t*3.1)
                    onset = i+random.randi_range(40,160+roundi(690*x))
                sample = (n-band)*.85*exp(-t*26)+struck*(sin(f*frequency)+.43*sin(f*frequency*.734))
                struck *= .984
            "scuff":
                sample = (.49*(band-low)+.25*sin(f*(710-166*t)+3*sin(f*19))+.1*n)*sin(PI*x)*(.76+.24*sin(f*63))
            "bush":
                sample = (.53*sin(f*89)+.62*low)*exp(-t*25)
                sample += (.27*sin(f*(328-380*t)+.56*sin(f*34))+.22*band)*sin(PI*x)*exp(-t*5)
            "relay","lever":
                var u = fmod(t,LENGTH[key]*.47)
                var base = 1250. if key=="relay" else 321.
                sample = (.41*sin(TAU*u*base)+.38*band+.24*n)*exp(-u*base*.18)*(.6 if x>.45 else 1.)
            "swish":
                sample = ((band-low)*.37+.42*low)*sin(PI*x)+.12*sin(f*380)*pow(x,8)*sin(PI*x)
            "induction":
                # Half-second loop, 60 Hz firing order at 1,800 rpm.
                sample = .26*sin(f*180+.3*sin(f*30))+.16*sin(f*360)+.28*band*pow(.5+.5*sin(f*60),4)
            "tread":
                sample = (.65*low+.14*band)*(.8+.2*sin(TAU*x*32))
            "slip":
                sample = (.37*sin(f*638+2.6*sin(f*12))+.17*sin(f*932+sin(f*22))+.27*band)*(.78+.22*sin(f*8))
            "wash":
                sample = (.42*n+.27*band+.44*low)*(.68+.32*sin(f*3))*sin(x*PI)
            "horn":
                sample = .34*sin(f*406)+.29*sin(f*482)+.13*sin(f*812)+.12*sin(f*964)
        if not loop: sample *= minf(1.,minf(i*.12,(count-i)*.012))
        elif key=="tread": sample *= minf(1.,minf(i*.015,(count-i)*.015))
        bytes.encode_s16(i*2,roundi(clampf(sample,-.95,.95)*32767))
    var result = AudioStreamWAV.new()
    result.format = AudioStreamWAV.FORMAT_16_BITS
    result.mix_rate = RATE
    result.data = bytes
    if loop:
        result.loop_end = count
        result.loop_mode = AudioStreamWAV.LOOP_FORWARD
    sounds[key] = result
    return result

func mount(car: Node3D):
    vehicle = car
    enabled = DisplayServer.get_name()!="headless"
    rng.seed = 77716
    old_height = car.position.y
    if not enabled: return
    for key in ["collision","glass","chassis","control","relay","induction","tread","slip","horn","water"]:
        var player = AudioStreamPlayer3D.new()
        player.name = "Niva_"+key
        player.bus = &"SFX"
        player.unit_size = 1.8
        player.max_distance = 26.
        player.max_db = -10.
        player.position = FLOOR
        add_child(player)
        voices[key] = player

func one(channel: String, key: String, db: float, point: Vector3, pitch = 1.):
    if not enabled or not is_inside_tree(): return
    var source = voices[channel]
    source.position = point
    source.volume_db = db
    source.pitch_scale = pitch*rng.randf_range(.957,1.042)
    source.stream = clip(key)
    source.play()

func bed(key: String, gain: float, pitch: float, point: Vector3, dt: float):
    var source = voices[key]
    if gain < .0008 and not source.playing: return
    if not source.playing:
        source.position = point
        source.volume_db = -58.
        source.pitch_scale = pitch
        source.stream = clip(key)
        source.play()
    var target = linear_to_db(maxf(.001,gain))
    source.volume_db = move_toward(source.volume_db,target,dt*265)
    source.pitch_scale = lerpf(source.pitch_scale,pitch,minf(1.,dt*14))
    if gain < .0008 and source.volume_db < -55.: source.stop()

func impact(speed: float, slide: float, glass: bool):
    if not enabled: return
    var force = clampf((absf(speed)+.34*absf(slide))/9.,0.,1.)
    if impact_delay>0 and force<last_force+.2 and not glass: return
    last_force = force
    impact_delay = .16
    if absf(slide) > .3 or absf(speed)<.7:
        one("collision","scuff",-27.+force*12.,FLOOR,1.2-.34*force)
    if absf(speed)>=.7:
        one("chassis","metal",-24.+force*13.,FLOOR,1.2-.42*force)
    if glass: one("glass","glass",-16.,DASH)

func tick(dt: float, state: Dictionary):
    if not enabled or dt <= 0.: return
    var engine = bool(state.get("engine",false))
    var winter = bool(state.get("winter",false))
    var speed = absf(state.get("speed",0.))
    var pedal = clampf(absf(state.get("throttle",0.)),0.,1.)
    var rpm = clampf(state.get("rpm",0.),720.,5600.)
    var inside = bool(state.get("occupied",false))
    var gear = int(state.get("gear",0))
    var glove = bool(state.get("glove",false))
    var lights = int(state.get("lights",false))+2*int(state.get("high",false))
    var blink = bool(state.get("blink",false)) and int(state.get("signal",0))!=0
    var wash = bool(state.get("wash",false))
    var pace = clampf(speed/12.,0.,1.)
    var slip = maxf(float(state.get("slip",0.)),pace*(.6 if state.get("braking",false) else .0))
    runtime = runtime+dt if engine else 0.
    bounce_delay -= dt
    impact_delay -= dt
    swipe_delay = maxf(swipe_delay-dt,-dt)
    var height = vehicle.position.y
    var rate = absf(height-old_height)/maxf(dt,.001)
    if prior:
        if inside and gear!=previous_gear: one("control","lever",-19.,Vector3(0,.76,0))
        if glove!=previous_glove: one("control","lever",-19.,Vector3(.4,.96,-.41),.72)
        if lights!=previous_lights: one("relay","relay",-23.,DASH,.83)
        if inside and blink!=previous_blink: one("relay","relay",-21.,DASH,1.2 if blink else .92)
        if wash and not previous_wash: one("water","wash",-17.,Vector3(0,1.1,-.54))
        if speed>.7 and rate>.065 and bounce_delay<=0. and impact_delay<=0.:
            bounce_delay = rng.randf_range(.39,.91)
            one("chassis","bush",-30.+minf(rate*27.,8.),FLOOR)
    if state.get("wipers",false) and swipe_delay<=0. and not wash:
        one("water","swish",-26.,DASH)
        swipe_delay += .725  # VehicleNivaCabin.WiperCycleSeconds / 2
    if not state.get("wipers",false): swipe_delay = 0.
    previous_wash = wash
    previous_blink = blink
    previous_gear = gear
    previous_glove = glove
    previous_lights = lights
    old_height = height
    prior = true
    if engine or speed>.02 or wash or inside or state.get("horn",false):
        tail = .55
    elif tail<=0.:
        return
    else:
        tail -= dt
    bed("induction",.073*pedal if engine else 0.,clampf(rpm/1800.,.44,2.6),Vector3(0,.75,-1.15),dt)
    bed("tread",pace*(.115 if winter else .082),.56+pace*.56,FLOOR,dt)
    bed("slip",clampf(slip-.12,0.,1.)*minf(1.,pace*4.)*(.055 if winter else .12),.74+pace*.36,FLOOR,dt)
    bed("horn",.18 if state.get("horn",false) else 0.,1.,Vector3(0,.76,-1.64),dt)
    exhaust(engine,winter,pedal,rpm)
    if generation<LENGTH.size():
        clip(LENGTH.keys()[generation])
        generation+=1

static func mist_mesh() -> QuadMesh:
    if plume: return plume
    var img = Image.create(64,64,false,Image.FORMAT_RGBA8)
    var noise = FastNoiseLite.new()
    noise.frequency = .081
    noise.seed = 2121
    for y in 64:
        for x in 64:
            var r = Vector2(x-31.5,y-31.5).length()/32.
            var alpha = (1.-smoothstep(.10,.99,r))*(.67+.40*noise.get_noise_2d(x,y))
            img.set_pixel(x,y,Color(.89,.93,.97,alpha))
    img.generate_mipmaps()
    var mat = StandardMaterial3D.new()
    mat.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
    mat.vertex_color_use_as_albedo = true
    mat.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
    mat.billboard_mode = BaseMaterial3D.BILLBOARD_PARTICLES
    mat.billboard_keep_scale = true
    mat.albedo_texture = ImageTexture.create_from_image(img)
    plume = QuadMesh.new()
    plume.size = Vector2(.53,.53)
    plume.material = mat
    return plume

func equip(puff: CPUParticles3D):
    puff.mesh = mist_mesh()
    puff.position = PIPE
    puff.color_ramp = Gradient.new()
    puff.color_ramp.offsets = PackedFloat32Array([0.,.12,.42,1.])
    puff.color_ramp.colors = PackedColorArray([Color(1,1,1,0),Color.WHITE,Color(1,1,1,.69),Color(1,1,1,0)])
    puff.gravity = Vector3(.045,.31,.06)
    puff.direction = Vector3(0,.09,1.)
    puff.spread = 20.
    puff.scale_amount_curve = Curve.new()
    puff.scale_amount_curve.add_point(Vector2(0,.18))
    puff.scale_amount_curve.add_point(Vector2(1,1.0))
    puff.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF

func exhaust(engine: bool, winter: bool, pedal: float, rpm: float):
    if not is_instance_valid(idle):
        idle = vehicle.get_node_or_null("ExhaustVaporIdle") as CPUParticles3D
        cold = vehicle.get_node_or_null("ExhaustVaporCold") as CPUParticles3D
        if idle: equip(idle)
        if cold: equip(cold)
    # The static art viewport has no controller and never spawns the normal pair.
    if not idle and not preview and runtime>.15:
        preview = CPUParticles3D.new()
        preview.emitting = false
        preview.name = "TailpipeMist"
        preview.amount = 16
        preview.lifetime = 1.35
        preview.local_coords = false
        equip(preview)
        add_child(preview)
    if preview:
        preview.emitting = engine and not idle
        if idle:
            preview.queue_free()
            preview = null
    if not engine: return
    mixed_load = .62*pedal+.38*clampf((rpm-800.)/4100.,0.,1.)
    var jet = .43+.68*mixed_load
    var opacity = (.215 if winter else .053)*(.85+.42*mixed_load)
    for puff in [idle,cold,preview]:
        if not puff: continue
        puff.initial_velocity_min = jet*.85
        puff.initial_velocity_max = jet*1.35
        puff.color = Color(1.,1.,1.,opacity*(1.16 if puff==cold else 1.))
