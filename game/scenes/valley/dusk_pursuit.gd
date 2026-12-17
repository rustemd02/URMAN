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

func _ready():
	pond=get_parent()
	w=pond.w
	home=Vector3(w.pier_start.x+9.2,w._at(w.pier_start)-.009,w.pier_start.y+.42)
	add_child(comb)
	comb.position=home
	comb.rotation.y=.27
	previous=home
	for sound in [steps,call,chime]:
		sound.unit_size=2.3
		sound.max_distance=19.
		sound.max_db=-5.
		add_child(sound)
	chime.position=home
	chime.volume_db=-17.
	chime.stream=preload("res://assets/audio/act1/foley/metal_rattle.wav")
	var path="res://scenes/valley/dusk_return.wav"
	call.stream=load(path) if ResourceLoader.exists(path) else AudioStreamWAV.load_from_file(path)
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

func _aimed():
	var ray=home-w.camera.global_position
	return ray.length()<2.62 and -w.camera.basis.z.dot(ray.normalized())>(.885 if held else .951)

func _unhandled_input(event):
	if Input.mouse_mode!=Input.MOUSE_MODE_CAPTURED: return
	var use=event is InputEventKey and event.pressed and not event.echo and event.physical_keycode==KEY_E
	var click=event is InputEventMouseButton and event.pressed and event.button_index==MOUSE_BUTTON_LEFT
	if not (use or click) or not _aimed(): return
	_toggle()
	get_viewport().set_input_as_handled()

func _toggle():
	held=not held
	comb.visible=not held
	chime.pitch_scale=1.08 if held else .86
	chime.play()
	steps.stop()
	call.stop()
	distance=0.
	quiet=0.
	delay=6.7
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
		comb.focus(_aimed())
		return
	if Input.mouse_mode!=Input.MOUSE_MODE_CAPTURED: return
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
	if timer>3.1 and pace<=0 and distance>2.6 and (walking or quiet<1.22):
		var origin=breadcrumbs[0]
		var point=Vector2(origin.x,origin.z)
		steps.position=origin+Vector3.UP*.15
		var material=0 if w._on_pier(point) else (6 if w._field(point).r<0. else 3)
		steps.stream=samples[material+randi_range(0,2)]
		steps.pitch_scale=randf_range(.68,.81)
		steps.volume_db=randf_range(-10.,-7.)
		steps.play()
		pace=randf_range(.47,.67)
	delay-=dt
	if delay>0 or (distance<3. and timer<10.): return
	count+=1
	call.position=_behind(1.05) if second else breadcrumbs[0]+Vector3.UP*1.35
	if not second and call.position.distance_to(w.camera.global_position)<1.9: call.position=_behind(3.1)
	call.pitch_scale=randf_range(.88,.96) if second else randf_range(.76,.83)
	call.volume_db=-9. if second else -6.
	call.play()
	delay=randf_range(16.,28.) if second else 1.71
	second=not second
