extends Node

const AUDIO = "res://assets/audio/"
const MOOD = "act1/sound_mood/"
var w
const CENTER = Vector2(3.5,46)
var dread = AudioStreamPlayer.new()
var branch:AudioStreamPlayer3D
var follower:AudioStreamPlayer3D
var quiet = 0.
var trail = 0.
var wait = 5.
var echo_count = 0
var next_echo = 0.
var steps = []
var buses: Array[StringName] = []
var tv:AudioStreamPlayer3D
var hiss:AudioStreamPlayer3D
var broken=AudioEffectDistortion.new()
var film_bus:StringName
var detuned=false
var street: StringName
var indoor: StringName
var reflection = AudioEffectDelay.new()
var tail = AudioEffectReverb.new()
var wall = AudioEffectLowPassFilter.new()
var enclosure = 0.
var tick = 0.

var previous: Vector2
var stride = 0.0
var step_index = 0
var variants = {}
var effort = 0.
var shadow_foot:AudioStreamPlayer3D
var pacing = false
var passed = false
var pace_delay = .27
var final_step = false
var shadow_z = 0.
var shadow_index = 0
var sounds = {}
var random = RandomNumberGenerator.new()

func _bus(label:String, destination:StringName, effects:Array) -> StringName:
	var id = AudioServer.bus_count
	AudioServer.add_bus()
	var bus_name = StringName("Dusk%s%d" % [label,get_instance_id()])
	AudioServer.set_bus_name(id,bus_name)
	AudioServer.set_bus_send(id,destination)
	for fx in effects:
		AudioServer.add_bus_effect(id,fx)
	buses.append(bus_name)
	return bus_name

func _exit_tree():
	while not buses.is_empty():
		var id = AudioServer.get_bus_index(buses.pop_back())
		if id>0:
			AudioServer.remove_bus(id)

func _mix():
	# Two short first reflections. Keep times fixed while walking to avoid pitch sweeps.
	reflection.set("tap1_delay_ms",23.)
	reflection.set("tap2_delay_ms",39.)
	reflection.set("tap1_pan",-.48)
	reflection.set("tap2_pan",.48)
	reflection.set("tap1_level_db",-60.)
	reflection.set("tap2_level_db",-60.)
	tail.room_size = .32
	tail.damping = .79
	tail.dry = 1.
	tail.wet = 0.
	street = _bus("Lane",&"Master",[reflection,tail])
	wall.cutoff_hz = 1300.
	indoor = _bus("Window",street,[wall])
	for side in [-.105,.105]:
		var pan = AudioEffectPanner.new()
		pan.pan = side
		var foot = AudioStreamPlayer.new()
		foot.bus = _bus("Foot"+str(steps.size()),street,[pan])
		add_child(foot)
		steps.append(foot)

func _acoustics(p:Vector2,dt:float):
	tick += dt
	if tick < .06: return
	var left = 0.
	var right = 0.
	var axis:Vector2 = Vector2(w.camera.basis.x.x,w.camera.basis.x.z).normalized()
	for lot in w.lots:
		var normal:Vector2 = lot.front
		var delta:Vector2 = lot.p+normal*2.7-p
		if delta.dot(normal)>0.: continue
		var side = delta.normalized().dot(axis)
		var strength = 1.-smoothstep(2.,11.,delta.length())
		left = maxf(left,strength*(.55-.45*side))
		right = maxf(right,strength*(.55+.45*side))
	var open_air = smoothstep(25.,39.,p.x)
	var factor = 1.-exp(-5.*tick)
	tick = 0.
	for i in 2:
		var key = "tap%d_level_db" % (i+1)
		var level = (left if i==0 else right)*(1.-open_air)
		var db = linear_to_db(.0005+.16*level)
		reflection.set(key,lerpf(reflection.get(key),db,factor))
	enclosure = lerpf(enclosure,minf(1.,left+right)*(1.-open_air),factor)
	tail.wet = .006+.098*enclosure
	var distance = p.distance_to(Vector2(w.tv_pos.x,w.tv_pos.z))
	wall.cutoff_hz = lerpf(wall.cutoff_hz,lerpf(2400.,690.,smoothstep(2.,13.,distance)),factor)

func _ready():
	w = get_parent()
	if DisplayServer.get_name() == "headless":
		set_process(false)
		return
	_mix()
	random.seed = 7135
	previous = Vector2(w.driver.position.x,w.driver.position.z)
	dread.stream = _loop(load(AUDIO+MOOD+"village_dread_layer.wav"))
	dread.volume_db = -65
	add_child(dread)
	dread.play()
	# The lane centre is 4.1 m from the pane. Stay silent at the next gate.
	tv = _source(w.tv_pos,3.2,5.5,-17,true)
	# Damage only the film soundtrack. Footsteps and voices stay legible.
	broken.mode=AudioEffectDistortion.MODE_LOFI
	broken.drive=.66
	broken.pre_gain=3.
	broken.post_gain=-3.
	broken.keep_hf_hz=7500.
	film_bus=_bus("Film",indoor,[broken])
	tv.bus=film_bus
	AudioServer.set_bus_effect_enabled(AudioServer.get_bus_index(tv.bus),0,false)
	hiss=_source(w.tv_pos,3.2,5.5,-66,true)
	hiss.max_db=-24.
	hiss.stream=_loop(load(AUDIO+MOOD+"tv_static.wav"))
	hiss.play()
	tv.stream = _loop(load(AUDIO+MOOD+"tv_movie.wav"))
	tv.play()
	var stove = _source(w.tv_pos+Vector3(-2,-.4,1),2,12,-10,true)
	stove.stream = _loop(load(AUDIO+MOOD+"stove.wav"))
	stove.play()
	branch = _source(Vector3.ZERO,7,30,-5)
	branch.stream = load(AUDIO+"act1/foley/forest/branch_crack.wav")
	follower = _source(Vector3.ZERO,5,20,-7)
	shadow_foot = _source(Vector3.ZERO,3.8,14,-10)
	var shore = _source(Vector3(w.pier_end.x,w.WATER+.3,w.pier_end.y),14,68,-7)
	shore.stream = _loop(load(AUDIO+"water_edge_ambience.wav"))
	shore.play()
	var woods = _loop(load(AUDIO+"kara_urman_edge_ambience.wav"))
	for i in 9:
		var p = CENTER+Vector2.from_angle(i*TAU/9)*45
		var leaves = _source(w._point(p,4),29,94,-13)
		leaves.stream = woods
		leaves.play(woods.get_length()*i/9.)
	_intervals(CENTER+Vector2(-7,9),"garmon",51,93,26)
	_intervals(CENTER+Vector2(-22,12),"dog_distant",38,89,44)
	for surface in ["wood","grass","wet_road","mud"]:
		sounds[surface] = []
		for i in 3:
			sounds[surface].append(load(AUDIO+"act1/footsteps/step_%s_%02d.wav"%[surface,i]))
	_intervals(Vector2(-16,38),"chatter",36,70,19,-19)
	_intervals(Vector2(22,54),"gate_squeak",48,112,23,-22)
	var hum = _source(w._point(Vector2(11,26),1.6),3,14,-23,true)
	hum.stream = _loop(load(AUDIO+MOOD+"house_hum.wav"))
	hum.play()

func _source(p:Vector3, near_m:float, far_m:float, db:float, behind_wall=false):
	var player = AudioStreamPlayer3D.new()
	player.bus = indoor if behind_wall else street
	player.position = p
	player.unit_size = near_m
	player.max_distance = far_m
	player.max_db = db+2.
	player.volume_db = db
	add_child(player)
	return player

# Private stream so scene-specific loops never change campaign resources.
func _loop(original:AudioStreamWAV) -> AudioStreamWAV:
	var clip = original.duplicate() as AudioStreamWAV
	clip.loop_end = roundi(clip.get_length()*clip.mix_rate)
	clip.loop_mode = AudioStreamWAV.LOOP_FORWARD
	return clip

func _intervals(p:Vector2, clip:String, low:float, high:float, radius:float, db=-15.):
	var player = _source(w._point(p,1.8),8,radius,db)
	player.stream = load(AUDIO+MOOD+clip+".wav")
	var timer = Timer.new()
	timer.one_shot = true
	add_child(timer)
	timer.timeout.connect(func():
		if player.position.distance_to(w.camera.position)<radius:
			player.play()
		timer.start(random.randf_range(low,high))
	)
	timer.start(random.randf_range(1.,low))

# One fixed origin behind the walker. Turning around must reveal the direction.
func _behind(metres:float):
	var back:Vector3 = w.camera.basis.z
	back.y = 0.
	var origin:Vector3 = w.driver.position+back.normalized()*metres
	return origin+Vector3.UP*.45+w.camera.basis.x*random.randf_range(-2.,2.)

func _process(dt):
	var pos:Vector3 = w.driver.position
	var p = Vector2(pos.x,pos.z)
	var distance = p.distance_to(previous)
	previous = p
	_acoustics(p,dt)
	var fear:float=w.dread
	var damaged= fear>.06
	if damaged!=detuned:
		detuned=damaged
		AudioServer.set_bus_effect_enabled(AudioServer.get_bus_index(film_bus),0,damaged)
	var clock:float=w.clock_time
	var snag=pow(maxf(0.,sin(clock*1.72+.57*sin(clock*2.15))),8.)
	tv.pitch_scale=1.-fear*(.22+.065*sin(clock*2.37)+.19*snag+.018*sin(clock*21.))
	broken.drive=clampf(.23+fear*(.43+.16*snag),0.,.9)
	hiss.volume_db=-66.+fear*(33.+7.*snag)
	var depth = smoothstep(0.,8.,maxf(maxf(18.-p.y,p.y-74.),-23.-p.x))
	if p.distance_to(w.POND)<55.: depth *= .15
	dread.volume_db = move_toward(dread.volume_db,maxf(lerpf(-62.,-14.,depth),lerpf(-62.,-18.,smoothstep(.06,.91,fear))),dt*10.)
	if distance>2. or not w.driver.is_on_floor() or Input.mouse_mode!=Input.MOUSE_MODE_CAPTURED:
		stride = 0.
		trail = 0.
		echo_count = 0
		return
	wait -= dt
	if depth < .28:
		trail = 0.
		echo_count = 0
	var speed = Vector2(w.driver.get_real_velocity().x,w.driver.get_real_velocity().z).length()
	effort = lerpf(effort,smoothstep(1.75,4.65,speed),1.-exp(-dt*9.))
	_pacing(dt,p,speed)
	if distance < dt*.12:
		quiet += dt
		if quiet>.42 and trail>1.3 and wait<=0.:
			follower.position = _behind(6.)
			echo_count = 2
			next_echo = 0.
			wait = random.randf_range(19.,34.)
			trail = 0.
		if echo_count>0:
			next_echo -= dt
			if next_echo<=0.:
				follower.stream = sounds["grass"][echo_count]
				follower.pitch_scale = random.randf_range(.68,.81)
				follower.play()
				echo_count -= 1
				next_echo = .53
		return
	quiet = 0.
	echo_count = 0
	trail += distance
	if trail>2.8 and wait<=0.:
		branch.position = _behind(5.2)
		branch.pitch_scale = random.randf_range(.77,.98)
		branch.play()
		trail = 0.
		wait = random.randf_range(1.2,2.1)
	# Match the camera's half-cycle in dusk_motion, including acceleration.
	stride += distance/lerpf(.81,1.31,smoothstep(1.75,4.65,speed))
	if stride < 1.: return
	stride = fmod(stride,1.)
	var side = -1. if step_index%2==0 else 1.
	var right:Vector3 = w.camera.basis.x
	var at_foot = p+Vector2(right.x,right.z)*(.105*side)
	var surface = _surface(at_foot)
	var foot:AudioStreamPlayer = steps[step_index%2]
	var index = (int(variants.get(surface,0))+random.randi_range(1,2))%3
	variants[surface] = index
	foot.stream = sounds[surface][index]
	step_index += 1
	foot.pitch_scale = .983+.053*effort+.014*side+random.randf_range(-.044,.044)
	foot.volume_db = -9.+3.*effort+random.randf_range(-1.,.75)-2.*(1.-smoothstep(.2,1.4,speed))
	foot.play()

# Parallel tracks behind the east fence. Never rotate the source with the head.
func _pacing(dt:float,p:Vector2,speed:float):
	if passed: return
	if not pacing:
		if absf(p.x-17.)>1.3 or p.y>65. or p.y<55. or w.driver.get_real_velocity().z>-.5:
			return
		pacing = true
		shadow_z = p.y+2.2
	var back:Vector3 = w.camera.basis.z
	if not final_step and (speed<.16 or back.z<.12 or p.y<50. or absf(p.x-17.)>1.55):
		final_step = true
		pace_delay = maxf(.24,pace_delay)
	pace_delay -= dt
	if pace_delay>0.: return
	shadow_z = move_toward(shadow_z,p.y+.85,lerpf(.83,1.38,effort))
	var point = Vector2(17.+w.FENCE+1.12+random.randf_range(-.12,.12),shadow_z)
	shadow_foot.position = w._point(point,.18)
	shadow_index = (shadow_index+random.randi_range(1,2))%3
	shadow_foot.stream = sounds["wood" if _on_walkway(point) else "grass"][shadow_index]
	shadow_foot.pitch_scale = random.randf_range(.73,.84)
	shadow_foot.volume_db = -9. if final_step else random.randf_range(-13.,-10.)
	shadow_foot.play()
	pace_delay = lerpf(.475,.291,effort)+random.randf_range(-.028,.028)
	if final_step: passed = true

# Sample the same hollows as ground.gdshader only at footfall.
func _grain(p:Vector2) -> float:
	var a = Vector3(p.x,p.y,p.x)*Vector3(.1031,.1030,.0973)
	a -= a.floor()
	a += Vector3.ONE*a.dot(Vector3(a.y,a.z,a.x)+Vector3.ONE*33.33)
	return fposmod((a.x+a.y)*a.z,1.)

func _noise(p:Vector2) -> float:
	var i = p.floor()
	var f = p-i
	f = f*f*(Vector2.ONE*3.-f*2.)
	return lerpf(lerpf(_grain(i),_grain(i+Vector2.RIGHT),f.x),
		lerpf(_grain(i+Vector2.DOWN),_grain(i+Vector2.ONE),f.x),f.y)

func _surface(p:Vector2) -> String:
	if w._on_pier(p) or _on_walkway(p): return "wood"
	var mask:Color = w._field(p)
	var fine = _noise(p*3.)
	var clump = _noise(p*1.23)
	var speck = _noise(p*19.)
	var edge = minf(mask.r,mask.g)+.21*(fine-.5)+.18*(clump-.5)+.11*(speck-.5)
	if edge>0.: return "grass"
	var hollows = .57*clump+.29*_noise(p*3.2)+.14*speck
	return "wet_road" if edge<-.14 and hollows>.68 else "mud"

func _on_walkway(p:Vector2):
	for lot in w.lots:
		var offset=p-lot.fence_edge
		var forward:Vector2=lot.front
		var depth=-offset.dot(forward)
		if depth>.14 and depth<2.71 and absf(offset.dot(forward.orthogonal())-4.15)<.44:
			return true
	return false
