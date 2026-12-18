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
var whisper_voice:AudioStreamWAV
var whispering=false
var surge=false
var side=1.
var stop_at=1.
var release_age=0.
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
	whisper_voice=preload("dusk_voice.gd").whisper(raw_voice)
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
	delay=2.3
	surge=false
	side=1.
	timer=0.
	count=0
	second=false
	breadcrumbs.clear()
	previous=w.driver.position
	breadcrumbs.append(previous)

func _behind(metres):
	var back:Vector3=w.camera.global_basis.z
	back.y=0
	return w.camera.global_position+back.normalized()*metres+w.camera.global_basis.x*side*(.29 if whispering else .72)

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
	# Crossing the outer gardens breaks the silence even after a quiet call.
	if fear>.62 and not surge:
		surge=true
		if count>0 and not second: delay=minf(delay,.42)
	delay-=dt*(1. if second else 1.+1.28*fear)
	if delay>0 or (distance<1.6 and timer<4.): return
	if call.playing or undertone.playing or cry_layer.playing: return
	count+=1
	answering=second
	attack=fear
	age=0.
	whispering=fear<.24 or (answering and fear<.76) or (count%5==4 and not answering)
	side=-side if answering or randf()<.64 else side
	var reach=.38 if whispering else lerpf(2.2,.82,fear)
	call.position=_behind(reach)
	undertone.position=call.position+Vector3.DOWN*.17
	cry_layer.position=call.position+Vector3.UP*.13
	call.stream=whisper_voice if whispering else (strained_voice if fear>.51 else raw_voice)
	undertone.stream=raw_voice if whispering else strained_voice
	rasp_delay=randf_range(.017,.041) if whispering else randf_range(.052,.098)
	stop_at=randf_range(1.05,1.26) if whispering else (randf_range(.85,.96) if answering else randf_range(1.17,1.46))
	release_age=randf_range(.33,.49)
	_voice_motion(0.,fear)
	call.play()
	second=not answering and not whispering and fear>.42 and (count==1 or randf()<.54)
	if second:
		delay=stop_at+(randf_range(.12,.32) if randf()<.56 else randf_range(.9,1.71))
	else:
		delay=randf_range(8.7,16.3) if not whispering else randf_range(5.1,10.)

func _voice_motion(dt:float,fear:float):
	var last=age
	age+=dt
	if age>=stop_at:
		if call.playing: call.stop()
		if undertone.playing: undertone.stop()
		if cry_layer.playing: cry_layer.stop()
		rasp_delay=0.
		return
	var release=1.-smoothstep(stop_at-.113,stop_at,age)
	var fade=linear_to_db(maxf(.0001,release))
	var strength=smoothstep(.34,.95,attack)
	var lift=smoothstep(.19,.52,age)
	var crack=smoothstep(.49,.79,age)
	if not whispering and strength>.01 and last<release_age and age>=release_age:
		cry_layer.volume_db=-80.
		cry_layer.play()
	if cry_layer.playing:
		var swell=smoothstep(release_age,release_age+.21,age)
		cry_layer.pitch_scale=.68+.16*strength+.14*lift-.31*crack+(.086 if answering else 0.)
		cry_layer.volume_db=linear_to_db(maxf(.0001,strength*swell*release))-16.
	if whispering:
		call.pitch_scale=.89-.19*crack+.023*sin(14.*age)
		call.volume_db=-13.5+fade
		undertone.pitch_scale=.78-.075*crack
		undertone.volume_db=-28.+fade
	else:
		var bend=.16*lift-.29*crack+.021*sin(41.*age)*lift
		call.pitch_scale=.86+.11*attack+strength*bend+(.087 if answering else 0.)
		call.volume_db=lerpf(-14.,-9.,fear)+strength*lift*1.35+fade
		undertone.pitch_scale=.74+.033*lift-.115*crack
		undertone.volume_db=lerpf(-24.,-16.5,fear)+fade
	if rasp_delay>0.:
		rasp_delay-=dt
		if rasp_delay<=0.: undertone.play()
