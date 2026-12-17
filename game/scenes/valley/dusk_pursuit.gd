extends Node3D
# A physical object and its original spot are the only interaction targets.
var comb=preload("dusk_comb.gd").new()
var home:Vector3
var held=false
var w
var pond
var steps=AudioStreamPlayer3D.new()
var call=AudioStreamPlayer3D.new()
var chime=AudioStreamPlayer3D.new()
var pool=SpotLight3D.new()
var breadcrumbs:Array[Vector3]=[]
var quiet=0.
var delay=0.
var second=false
var pace=0.
var distance=0.
var previous:Vector3
var count=0
var timer=0.
var samples=[]
var prompt=Label.new()
var raw_voice:AudioStreamWAV
var strained_voice:AudioStreamWAV
var undertone=AudioStreamPlayer3D.new()
var cry_layer=AudioStreamPlayer3D.new()
var attack=0.
var age=0.
var answering=false
var rasp_delay=0.
var step_variant=0

func _ready():
	pond=get_parent()
	w=pond.w
	home=Vector3(w.pier_start.x+9.2,w._at(w.pier_start)-.009,w.pier_start.y+.42)
	w.comb_origin=Vector2(home.x,home.z)
	add_child(comb)
	comb.position=home
	comb.rotation.y=.27
	previous=home
	for sound in [steps,call,chime,undertone,cry_layer]:
		sound.unit_size=2.3
		sound.max_distance=19.
		sound.max_db=-5.
		add_child(sound)
	chime.position=home
	chime.volume_db=-17.
	chime.stream=preload("res://assets/audio/act1/foley/metal_rattle.wav")
	var path="res://scenes/valley/dusk_return.wav"
	raw_voice=load(path) if ResourceLoader.exists(path) else AudioStreamWAV.load_from_file(path)
	strained_voice=preload("dusk_voice.gd").strain(raw_voice)
	call.stream=raw_voice
	undertone.stream=strained_voice
	# Let the last vowel open into a shriek. Use only one call from the
	# forest recording, keeping its attack off the initial consonant.
	cry_layer.stream=preload("res://assets/audio/act1/foley/forest/fox_scream.wav")
	cry_layer.max_db=-13.
	# Keep proximity panning, but never boost the lower voice inside unit_size.
	for voice in [call,undertone,cry_layer]:
		voice.attenuation_model=AudioStreamPlayer3D.ATTENUATION_DISABLED
	_prompt_setup()
	for surface in ["wood","grass","mud"]:
		for i in 3:
			samples.append(load("res://assets/audio/act1/footsteps/step_%s_%02d.wav"%[surface,i]))
	add_child(pool)
	pool.position=home+Vector3(.34,2.4,-1.25)
	pool.look_at(home,Vector3.UP)
	pool.light_color=Color("e7d4a3")
	pool.light_energy=6.9
	pool.spot_angle=21.
	pool.spot_range=4.2
	pool.spot_attenuation=1.65
	pool.light_volumetric_fog_energy=.075
	pool.shadow_enabled=true

func _prompt_setup():
	var layer=CanvasLayer.new()
	add_child(layer)
	layer.add_child(prompt)
	prompt.text="E   Взять гребень"
	prompt.horizontal_alignment=HORIZONTAL_ALIGNMENT_CENTER
	prompt.vertical_alignment=VERTICAL_ALIGNMENT_CENTER
	prompt.mouse_filter=Control.MOUSE_FILTER_IGNORE
	prompt.anchor_right=1.
	prompt.anchor_top=.845
	prompt.anchor_bottom=.94
	prompt.add_theme_color_override("font_color",Color("fff1d7"))
	prompt.add_theme_color_override("font_outline_color",Color("101118bf"))
	prompt.visible=false
	get_viewport().size_changed.connect(_prompt_size)
	_prompt_size()

func _prompt_size():
	var px=maxi(17,roundi(get_viewport().get_visible_rect().size.y*.026))
	prompt.add_theme_font_size_override("font_size",px)
	prompt.add_theme_constant_override("outline_size",maxi(2,roundi(px*.12)))

func _near_comb() -> bool:
	var p=Vector2(w.driver.position.x,w.driver.position.z)
	return w._on_pier(p) and p.distance_squared_to(Vector2(home.x,home.z))<=1.8*1.8

func _aimed():
	var ray=home-w.camera.global_position
	return ray.length()<2.62 and -w.camera.basis.z.dot(ray.normalized())>(.885 if held else .951)

func _unhandled_input(event):
	if Input.mouse_mode!=Input.MOUSE_MODE_CAPTURED: return
	var use=event is InputEventKey and event.pressed and not event.echo and event.physical_keycode==KEY_E
	var click=event is InputEventMouseButton and event.pressed and event.button_index==MOUSE_BUTTON_LEFT
	if not (use or click): return
	if use and not held:
		if not _near_comb(): return
	elif not _aimed(): return
	_toggle()
	get_viewport().set_input_as_handled()

func _toggle():
	held=not held
	w.comb_taken=held
	prompt.visible=false
	comb.visible=not held
	chime.pitch_scale=1.08 if held else .86
	chime.play()
	steps.stop()
	call.stop()
	undertone.stop()
	cry_layer.stop()
	rasp_delay=0.
	pace=0.
	distance=0.
	quiet=0.
	delay=3.2
	timer=0.
	count=0
	second=false
	breadcrumbs.clear()
	previous=w.driver.position
	breadcrumbs.append(previous)

func _behind(metres):
	var back:Vector3=w.camera.global_basis.z
	back.y=0
	return w.camera.global_position+back.normalized()*metres+w.camera.global_basis.x*(.79 if count%2 else -.68)

func _process(dt):
	if not held:
		prompt.visible=Input.mouse_mode==Input.MOUSE_MODE_CAPTURED and _near_comb()
		comb.focus(prompt.visible)
		return
	if Input.mouse_mode!=Input.MOUSE_MODE_CAPTURED: return
	var fear=clampf(w.dread,0.,1.)
	_voice_motion(dt,fear)
	timer+=dt
	var p:Vector3=w.driver.position
	var travel=p.distance_to(previous)
	previous=p
	distance+=travel
	if p.distance_to(breadcrumbs[-1])>.32:
		breadcrumbs.append(p)
		if breadcrumbs.size()>14: breadcrumbs.pop_front()
	var walking=travel>dt*.18
	quiet=0. if walking else quiet+dt
	pace-=dt
	if timer>1.6 and pace<=0 and distance>1.5 and (walking or quiet<.68+.54*fear):
		var index=maxi(0,breadcrumbs.size()-1-roundi(lerpf(9.,3.,fear)))
		var origin=breadcrumbs[index]
		var point=Vector2(origin.x,origin.z)
		steps.position=origin+Vector3.UP*.15
		var material=0 if w._on_pier(point) else (6 if w._field(point).r<0. else 3)
		step_variant=(step_variant+randi_range(1,2))%3
		steps.stream=samples[material+step_variant]
		steps.pitch_scale=randf_range(.73,.85)+fear*.1
		steps.volume_db=lerpf(-14.,-9.,fear)+randf_range(-.7,.7)
		steps.play()
		pace=lerpf(.58,.33,fear)+randf_range(-.043,.043)
	# Count down faster as the distance grows, even during a long silence.
	delay-=dt*(1. if second else 1.+1.45*fear)
	if delay>0 or (distance<1.6 and timer<5.): return
	if call.playing or undertone.playing: return
	count+=1
	answering=second
	attack=fear
	age=0.
	var reach=lerpf(2.35,.86,fear)
	call.position=_behind(reach*(.79 if answering else 1.))
	undertone.position=call.position+Vector3.DOWN*.22
	cry_layer.position=call.position+Vector3.UP*.13
	# Keep the bright, intelligible voice in front of a delayed lower register.
	call.stream=strained_voice if answering or fear>.53 else raw_voice
	rasp_delay=lerpf(.061,.026,fear)
	_voice_motion(0.,fear)
	call.play()
	second=not answering and fear>.42
	delay=call.stream.get_length()/call.pitch_scale+.06 if second else randf_range(11.,14.)

func _voice_motion(dt:float,fear:float):
	var last=age
	age+=dt
	if attack>.45 and last<.385 and age>=.385 and call.playing:
		cry_layer.play()
	if cry_layer.playing:
		var strength=smoothstep(.45,1.,attack)
		var swell=smoothstep(.385,.57,age)*(1.-smoothstep(1.02,1.61,age))
		cry_layer.pitch_scale=.61+.22*strength+.094*sin((age-.39)*4.5)+(.056 if answering else 0.)
		cry_layer.volume_db=linear_to_db(maxf(.0001,strength*swell)) - (13.5 if answering else 17.)
		if age>=1.61: cry_layer.stop()
	var rise=smoothstep(.15,.48,age)
	var break_off=smoothstep(.54,.81,age)
	var cry=attack*(.071*rise-.12*break_off+.012*sin(38.*age)*rise)
	call.pitch_scale=lerpf(.88,1.005,attack)+cry+(.068 if answering else 0.)
	call.volume_db=lerpf(-14.,-7.5,fear)+(.65 if answering else 0.)
	undertone.pitch_scale=lerpf(.747,.829,attack)-.035*break_off
	undertone.volume_db=lerpf(-25.,-18.,fear)
	if rasp_delay>0.:
		rasp_delay-=dt
		if rasp_delay<=0.: undertone.play()
