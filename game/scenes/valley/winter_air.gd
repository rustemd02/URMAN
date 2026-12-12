extends Node3D
## Presentation only. All voices belong to this node, without global bus changes.
const AUDIO = "res://assets/audio/"
const RADIO = AUDIO + "act1/radio/music-one.wav"
const MOOD = "act1/sound_mood/"
const STREET = ["tit", "gate", "axe", "magpie", "dog", "shovel", "bullfinch"]
const RIVERBANK = ["raven", "crows", "forest_branch"]

var world
var rng = RandomNumberGenerator.new()
var wind: AudioStreamPlayer
var river: AudioStreamPlayer3D
var motor: AudioStreamPlayer
var radio: AudioStreamPlayer
var steps: AudioStreamPlayer
var voice: AudioStreamPlayer3D
var clips = {}
var music_on = false
var previous_mode = -1
var next_event = 4.5
var last_call = ""
var step_distance = 0.0
var step_index = 0
var check_timer = 0.0
var sheltered = false
var snow = MultiMeshInstance3D.new()
var birds: MultiMeshInstance3D
var flight_time = 0.0
var flight_start = Vector3.ZERO
var flight_vector = Vector3.ZERO

func setup(village):
	world = village
	rng.seed = 781967
	_snowfield()
	_flock()
	if DisplayServer.get_name() == "headless":
		set_physics_process(false)
		set_process(false)
		set_process_unhandled_input(false)
		return
	if world.campaign:
		# The campaign owns foot contacts, radio, wind and engine.
		river=AudioStreamPlayer3D.new()
		voice=AudioStreamPlayer3D.new()
		add_child(river)
		add_child(voice)
		river.stream=load(AUDIO+"water_edge_ambience.wav")
		river.unit_size=13
		river.max_distance=68
		voice.unit_size=8
		voice.max_distance=46
		for k in STREET+RIVERBANK:
			var folder="act1/village_life/" if k in ["dog","shovel"] else MOOD
			clips[k]=load(AUDIO+folder+k+".wav")
		set_process_unhandled_input(false)
		return
	wind = AudioStreamPlayer.new()
	river = AudioStreamPlayer3D.new()
	motor = AudioStreamPlayer.new()
	radio = AudioStreamPlayer.new()
	steps = AudioStreamPlayer.new()
	voice = AudioStreamPlayer3D.new()
	for player in [wind, river, motor, radio, steps, voice]:
		add_child(player)
	for key in STREET + RIVERBANK:
		var folder = "act1/village_life/" if key in ["dog", "shovel"] else MOOD
		clips[key] = load(AUDIO + folder + key + ".wav")
	for terrain in ["soft", "packed"]:
		for n in 3:
			var id = terrain + "_0" + str(n)
			clips[id] = load(AUDIO + "act1/footsteps/step_snow_" + id + ".wav")
	wind.volume_db = -14
	wind.stream = load(AUDIO + "kara_urman_edge_ambience.wav")
	wind.finished.connect(wind.play.bind(0.0))
	wind.play()
	river.unit_size = 13
	river.max_distance = 68
	river.max_db = -3
	river.stream = load(AUDIO + "water_edge_ambience.wav")
	voice.unit_size = 8
	voice.max_distance = 46
	voice.max_db = -10
	motor.volume_db = -54
	motor.stream = _motor_loop()
	radio.volume_db = -5
	radio.finished.connect(radio.play.bind(0.0))
	steps.volume_db = -2

func _unhandled_input(event):
	if event is InputEventKey and event.pressed and not event.echo and event.physical_keycode == KEY_M and world.mode == 0:
		music_on = not music_on
		_tune()

func _tune():
	if radio.stream == null:
		if not music_on or world.mode != 0: return
		var status = ResourceLoader.load_threaded_get_status(RADIO)
		if status == ResourceLoader.THREAD_LOAD_INVALID_RESOURCE and ResourceLoader.exists(RADIO):
			if ResourceLoader.load_threaded_request(RADIO) == OK: return
		if status == ResourceLoader.THREAD_LOAD_IN_PROGRESS: return
		if status == ResourceLoader.THREAD_LOAD_LOADED:
			radio.stream = ResourceLoader.load_threaded_get(RADIO)
		else:
			radio.stream = load(AUDIO + MOOD + "song_iske_kara_urman.wav")
	if music_on and world.mode == 0:
		if radio.stream_paused: radio.stream_paused = false
		elif not radio.playing: radio.play()
	elif radio.playing:
		radio.stream_paused = true

# Adapt the 780 RPM, two pulses per revolution synth of VehicleMechanicalAudio.
# Bake one periodic mono loop on entry, so the audio thread handles pitch alone.
func _motor_loop():
	const RATE = 11025
	var pcm = PackedByteArray()
	pcm.resize(RATE * 2)
	var hiss = 0.0
	for i in RATE:
		var t = TAU * i / RATE
		var cycle = 26 * t + .12 * sin(t * 3)
		var pulse = sin(cycle)
		var rumble = pulse * .27 + sin(2 * cycle + .7) * .17 + sin(3 * cycle + 1.2) * .105
		hiss = lerpf(hiss, rng.randf_range(-1,1), .42)
		var valves = hiss * (.04 + .28 * pow(maxf(0,pulse),10))
		pcm.encode_s16(i * 2, int((rumble * (1 + .068 * sin(t*5)) + valves) * 29500))
	var sound = AudioStreamWAV.new()
	sound.format = AudioStreamWAV.FORMAT_16_BITS
	sound.mix_rate = RATE
	sound.data = pcm
	sound.loop_mode = AudioStreamWAV.LOOP_FORWARD
	sound.loop_end = RATE
	return sound

func _physics_process(dt):
	if world.campaign:
		if not world.ready_for_input or not is_instance_valid(world.camera): return
		check_timer-=dt
		if check_timer>0.: return
		check_timer=.18
		var pos=world.to_local(world.camera.global_position)
		var water=world._river_z(pos.x)
		if absf(pos.z-water)<62. and snow.visible:
			river.position=world._point(Vector2(pos.x,water),1.)
			river.volume_db=-10 if world.mode==0 else -4
			if not river.playing: river.play()
		elif river.playing: river.stop()
		if not world.in_menu and snow.visible:
			next_event-=.18
			if next_event<=0: _event(pos,pos.z>water+24. and pos.z<360.)
		return
	if previous_mode != world.mode:
		previous_mode = world.mode
		step_distance = .45
		check_timer = 0.0
		_tune()
	if world.mode == 1 and world.driver.is_on_floor():
		var v = world.driver.get_real_velocity()
		var pace = Vector2(v.x,v.z).length()
		step_distance += minf(pace, 9.0) * dt
		if step_distance > (.91 if pace < 4.5 else 1.37):
			step_distance = 0.0
			step_index = (step_index + rng.randi_range(1,2)) % 3
			var foot = world.driver.global_position
			var packed = world.has_method("_field") and world._field(Vector2(foot.x,foot.z)).r < 0
			steps.stream = clips[("packed" if packed else "soft") + "_0" + str(step_index)]
			steps.pitch_scale = rng.randf_range(.91,1.08)
			steps.play()
	check_timer -= dt
	if check_timer > 0: return
	check_timer = .18
	var ear = world.camera.global_position
	var ground = Vector2(ear.x,ear.z)
	if world.mode == 1:
		var roof_query = PhysicsRayQueryParameters3D.create(ear, ear + Vector3.UP * 5, 1, [world.driver.get_rid()])
		sheltered = not get_world_3d().direct_space_state.intersect_ray(roof_query).is_empty()
	else:
		sheltered = false
	snow.visible = not sheltered and world.mode != 2
	var bank_z = world._river_z(ear.x)
	if world.mode != 2 and absf(ear.z-bank_z) < 68:
		river.global_position = world._point(Vector2(ear.x,bank_z),1.)
		river.volume_db = -9 if sheltered or world.mode == 0 else -1
		if not river.playing: river.play()
	elif river.playing: river.stop()
	if music_on and world.mode == 0 and not radio.playing: _tune()
	if next_event <= 0 and world.mode != 2 and not sheltered:
		var near_houses = minf(ground.distance_to(world.home),ground.distance_to(world.market)) < 185
		_event(ear,near_houses and ear.z > bank_z)

func _event(ear:Vector3, near_houses:bool):
	var pool = STREET if near_houses else RIVERBANK
	var k = rng.randi_range(0,pool.size()-1)
	if pool[k] == last_call: k=(k+1)%pool.size()
	last_call = pool[k]
	next_event = rng.randf_range(11,24) if near_houses else rng.randf_range(24,46)
	var offset = Vector2.RIGHT.rotated(rng.randf_range(0, TAU)) * rng.randf_range(9.,19.)
	var high = last_call in ["tit","bullfinch","raven","crows","magpie"]
	voice.position = world._point(Vector2(ear.x,ear.z) + offset, 6. if high else 1.4)
	voice.stream = clips[last_call]
	voice.volume_db = -14 if world.mode == 0 else -9
	voice.pitch_scale = rng.randf_range(.94,1.05)
	voice.play()
	if high and birds != null and not world.low:
		var forward = -world.camera.global_basis.z
		forward.y = 0
		if forward.length_squared()<.02: return
		forward = forward.normalized()
		var across = forward.cross(Vector3.UP) * (-1 if rng.randf()<.5 else 1)
		flight_start = ear + forward * 19 - across * 31 + Vector3.UP * rng.randf_range(8.,12.)
		flight_vector = across * 62 + forward * 7
		flight_time = 7.
		birds.position = flight_start
		birds.look_at(world.to_global(flight_start + flight_vector))
		birds.visible = true

func _process(dt):
	if not world.campaign:
		next_event -= dt
		var driving = world.mode == 0
		var rate = absf(world.speed)
		var motor_db = -54.
		if driving:
			if not motor.playing: motor.play()
			var gear = 1. if rate < 6. else (1.55 if rate < 12. else 2.12)
			var pitch = 1. + rate * .19 / gear
			motor.pitch_scale = lerpf(motor.pitch_scale,pitch,1.-exp(-dt*5.5))
			motor_db = -25. + minf(6.,rate*.56)
		elif motor.volume_db < -53.9 and motor.playing:
			motor.stop()
		motor.volume_db = move_toward(motor.volume_db,motor_db,dt*74.)
		var wind_db = -19. if sheltered else (-13. if driving or world.mode == 2 else -6.)
		wind.volume_db = move_toward(wind.volume_db,wind_db,dt*14.)
	if flight_time > 0:
		flight_time = maxf(0.,flight_time-dt)
		var t = 1. - flight_time / 7.
		birds.position = flight_start + flight_vector * t + Vector3.UP * sin(t * PI) * 2.
		birds.visible = flight_time > 0.

func _instances(node:MultiMeshInstance3D,mesh:Mesh,count:int,code:String):
	var shader = Shader.new()
	shader.code = code
	var mat = ShaderMaterial.new()
	mat.shader = shader
	node.material_override = mat
	var batch = MultiMesh.new()
	batch.transform_format = MultiMesh.TRANSFORM_3D
	batch.mesh = mesh
	batch.instance_count = count
	node.multimesh = batch
	node.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	add_child(node)
	return batch

# Wrap in camera-relative cells in the vertex shader. Existing flakes stay in
# world space when a car moves. No per-frame particle simulation or CPU writes.
func _snowfield():
	var quad = QuadMesh.new()
	quad.size = Vector2.ONE
	var batch = _instances(snow,quad,1300 if world.low else 3100,"""
shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never, skip_vertex_transform;
varying float fade;
void vertex() {
	vec3 seed = MODEL_MATRIX[3].xyz;
	vec3 wind = vec3(.38, -1.02 - .04*seed.y, .13);
	vec3 span = vec3(24.,14.,24.);
	vec3 drift = wind*TIME + vec3(.44*sin(TIME*1.1 + seed.y),0.,.26*cos(.81*TIME+seed.x));
	vec3 delta = mod(seed + drift - CAMERA_POSITION_WORLD + .5*span,span) - .5*span;
	float dist = length(delta);
	fade = smoothstep(.65,2.1,dist) * (1.-smoothstep(7.,11.95,dist)) * (1.-smoothstep(5.,6.98,abs(delta.y)));
	VERTEX = mat3(VIEW_MATRIX)*delta + vec3(VERTEX.xy * vec2(.034,.047)*(1.+delta.z*.032),0.);
}
void fragment() {
	ALBEDO = vec3(.77,.85,1.);
	ALPHA = fade * .84 * (1.-smoothstep(.1,.48,length(UV-.5)));
}
""")
	batch.custom_aabb = AABB(Vector3(-1500,-500,-1500),Vector3(3000,1200,3000))
	for i in batch.instance_count:
		batch.set_instance_transform(i, Transform3D(Basis.IDENTITY, Vector3(rng.randf_range(-12,12),rng.randf_range(-7,7),rng.randf_range(-12,12))))

func _flock():
	if world.low: return
	birds = MultiMeshInstance3D.new()
	var shape = SurfaceTool.new()
	shape.begin(Mesh.PRIMITIVE_TRIANGLES)
	for side in [-1,1]:
		for v in [Vector3(0,0,-.12),Vector3(.32*side,.02,.025),Vector3(.04*side,0,.065),
				Vector3(0,0,-.17),Vector3(.065*side,0,.01),Vector3(0,-.03,.185)]:
			shape.add_vertex(v)
	var batch = _instances(birds,shape.commit(),4,"""
shader_type spatial;
render_mode unshaded, cull_disabled;
void vertex(){
	float phase = TIME*23. + float(INSTANCE_ID)*1.81;
	VERTEX.y += abs(VERTEX.x)*sin(phase)*.7;
}
void fragment(){ ALBEDO=vec3(.033,.039,.047); }
""")
	for i in batch.instance_count:
		var offset = Vector3(i*.93, .61*sin(i*3.82), i*1.72)
		batch.set_instance_transform(i,Transform3D(Basis.IDENTITY,offset))
	birds.visible = false
