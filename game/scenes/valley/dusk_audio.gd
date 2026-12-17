extends Node

const AUDIO = "res://assets/audio/"
const MOOD = "act1/sound_mood/"
var w
const CENTER = Vector2(-25,38)
var dread = AudioStreamPlayer.new()
var branch:AudioStreamPlayer3D
var follower:AudioStreamPlayer3D
var quiet = 0.
var trail = 0.
var wait = 5.
var echo_count = 0
var next_echo = 0.
var steps = AudioStreamPlayer.new()
var previous: Vector2
var stride = 0.0
var step_index = 0
var sounds = {}
var random = RandomNumberGenerator.new()

func _ready():
	w = get_parent()
	if DisplayServer.get_name() == "headless":
		set_process(false)
		return
	random.seed = 7135
	previous = Vector2(w.driver.position.x,w.driver.position.z)
	dread.stream = _loop(load(AUDIO+MOOD+"village_dread_layer.wav"))
	dread.volume_db = -65
	add_child(dread)
	dread.play()
	var tv = _source(w.tv_pos,4,22,-9)
	tv.stream = _loop(load(AUDIO+MOOD+"tv_movie.wav"))
	tv.play()
	var stove = _source(w.tv_pos+Vector3(-2,-.4,1),2,12,-9)
	stove.stream = _loop(load(AUDIO+MOOD+"stove.wav"))
	stove.play()
	branch = _source(Vector3.ZERO,7,30,-5)
	branch.stream = load(AUDIO+"act1/foley/forest/branch_crack.wav")
	follower = _source(Vector3.ZERO,5,20,-7)
	var shore = _source(Vector3(w.pier_end.x,w.WATER+.3,w.pier_end.y),14,68,-7)
	shore.stream = _loop(load(AUDIO+"water_edge_ambience.wav"))
	shore.play()
	var woods = _loop(load(AUDIO+"kara_urman_edge_ambience.wav"))
	for i in 9:
		var p = CENTER+Vector2.from_angle(i*TAU/9)*89
		var leaves = _source(w._point(p,4),29,94,-13)
		leaves.stream = woods
		leaves.play(woods.get_length()*i/9.)
	_intervals(CENTER+Vector2(12,9),"garmon",51,93,26)
	_intervals(CENTER+Vector2(-30,20),"dog_distant",38,89,44)
	for surface in ["wood","grass","wet_road","mud"]:
		sounds[surface] = []
		for i in 3:
			sounds[surface].append(load(AUDIO+"act1/footsteps/step_%s_%02d.wav"%[surface,i]))
	steps.max_polyphony = 3
	add_child(steps)

func _source(p:Vector3, near_m:float, far_m:float, db:float):
	var player = AudioStreamPlayer3D.new()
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

func _intervals(p:Vector2, clip:String, low:float, high:float, radius:float):
	var player = _source(w._point(p,1.8),8,radius,-10)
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
	var depth = smoothstep(58.,88.,p.distance_to(CENTER))
	if p.distance_to(w.POND)<55.: depth *= .15
	dread.volume_db = move_toward(dread.volume_db,lerpf(-62.,-14.,depth),dt*10.)
	if distance>2. or not w.driver.is_on_floor() or Input.mouse_mode!=Input.MOUSE_MODE_CAPTURED:
		stride = 0.
		trail = 0.
		echo_count = 0
		return
	wait -= dt
	if depth < .28:
		trail = 0.
		echo_count = 0
	if distance < dt*.12:
		quiet += dt
		if quiet>.42 and trail>4. and wait<=0.:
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
	if trail>12. and wait<=0.:
		branch.position = _behind(9.)
		branch.pitch_scale = random.randf_range(.77,.98)
		branch.play()
		trail = 0.
		wait = random.randf_range(3.,7.)
	stride += distance
	var running = w.driver.get_real_velocity().length()>3.
	var length_m = 1.43 if running else .82
	if stride < length_m: return
	stride -= length_m
	var surface = "grass"
	if w._on_pier(p):
		surface = "wood"
	elif pos.distance_to(w.tv_pos)<4.:
		surface = "wood"
	else:
		var mask:Color = w._field(p)
		if mask.r<=0.: surface = "wet_road"
		elif mask.g<=0.: surface = "mud"
	steps.stream = sounds[surface][step_index%3]
	step_index += 1
	steps.pitch_scale = random.randf_range(.92,1.08)
	steps.volume_db = -6. if running else -9.
	steps.play()
