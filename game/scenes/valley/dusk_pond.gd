extends Node3D
const UP=Vector3.UP

# The player always owns the camera. Once the dive starts the encounter
# continues even when the player turns around or runs back up the bank.
enum Phase { WAITING, SEATED, DIVE, SUBMERGED, GONE }
var phase=Phase.WAITING
var elapsed=0.
var seen=0.
var lake=ShaderMaterial.new()
var wait=0.
var silhouette:Array[GeometryInstance3D]=[]
var opacity=-1.
var age=8.
var voice=AudioStreamPlayer3D.new()
var laugh=AudioStreamPlayer3D.new()
var splash=preload("dusk_splash.gd").new()
var tip:Vector3
var seat:Vector3
var w
var figure=Node3D.new()
var actor=preload("res://assets/third_party/rocketbox/Naila.glb").instantiate()
var player:AnimationPlayer
var head:Skeleton3D
var veil=Node3D.new()
var head_index:int
var rear:Vector3
var halo=OmniLight3D.new()

func _ready():
	w=get_parent()
	tip=Vector3(w.pier_end.x,w.WATER,w.pier_end.y)
	seat=tip+Vector3(-2.95,0.,2.85)
	var fog=FogVolume.new()
	fog.size=Vector3(154,12,126)
	fog.position=Vector3(98,w.WATER+2,43)
	fog.material=ShaderMaterial.new()
	fog.material.shader=preload("dusk_mist.gdshader")
	add_child(fog)
	lake.shader=preload("dusk_water.gdshader")
	lake.set_shader_parameter("ripple",load(w.PAINT+"snow_micro_normal.png"))
	for node in w.get_children():
		if node is MeshInstance3D and node.mesh is PlaneMesh:
			node.material_override=lake
	voice.max_distance=38
	voice.unit_size=8
	voice.volume_db=-8
	add_child(voice)
	# ZyryTSounds, witch (laughing).wav, CC0
	# https://freesound.org/people/ZyryTSounds/sounds/237984/
	var path="res://scenes/valley/dusk_lake_voice.mp3"
	laugh.stream=load(path) if ResourceLoader.exists(path) else AudioStreamMP3.load_from_file(path)
	laugh.unit_size=3.4
	laugh.max_distance=28.
	laugh.pitch_scale=.88
	laugh.volume_db=-12.
	laugh.max_db=-10.
	add_child(laugh)
	add_child(splash)
	_silhouette()
	add_child(preload("dusk_pursuit.gd").new())

func _silhouette():
	var ink=StandardMaterial3D.new()
	ink.albedo_color=Color("090e12")
	ink.roughness=.82
	ink.cull_mode=BaseMaterial3D.CULL_DISABLED
	add_child(figure)
	figure.add_child(actor)
	for m in actor.find_children("*","MeshInstance3D",true,false):
		m.visible="LOD1" not in m.name
		if m.visible: silhouette.append(m)
		m.material_override=ink
		m.cast_shadow=GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	player=actor.find_child("*AnimationPlayer*",true,false)
	head=actor.find_children("*","Skeleton3D",true,false)[0]
	head_index=head.find_bone("Head")
	player.play("Naila_Bench")
	player.advance(0.)
	player.speed_scale=.45
	figure.position=seat-UP*.49
	figure.rotation.y=.07
	figure.add_child(veil)
	# Tapered locks hang from the nape, dipping below the surface.
	for i in 11:
		var lock=MeshInstance3D.new()
		var shape=CylinderMesh.new()
		var k=(i-5.)/5.
		shape.top_radius=.051
		shape.bottom_radius=.009
		shape.height=.84-.22*absf(k)+.09*sin(i*2.7)
		shape.radial_segments=7
		shape.rings=2
		lock.mesh=shape
		lock.material_override=ink
		lock.position=Vector3(k*.118,-shape.height*.5,-.092)
		lock.rotation=Vector3(.158+.062*sin(i),0,k*.135)
		veil.add_child(lock)
		silhouette.append(lock)
	halo.position=seat+Vector3(1.42,.84,.12)
	halo.omni_range=4.8
	halo.light_color=Color("8da5ac")
	halo.light_energy=0.
	halo.light_volumetric_fog_energy=1.35
	add_child(halo)
	figure.hide()

func _reveal(amount:float):
	if amount==opacity: return
	opacity=amount
	for mesh in silhouette:
		mesh.transparency=1.-amount
	halo.light_energy=.78*amount

func _phase(next):
	phase=next
	elapsed=0.

func _waves(at:Vector3):
	age=0.
	lake.set_shader_parameter("source",Vector2(at.x,at.z))

func _process(dt):
	elapsed+=dt
	age+=dt
	lake.set_shader_parameter("age",age)
	var eye:Vector3=w.camera.global_position
	var to_seat=seat+UP*.56-eye
	var dist=to_seat.length()
	if phase==Phase.WAITING:
		if dist>47.: return
		figure.show()
		_phase(Phase.SEATED)
	if phase<=Phase.DIVE:
		veil.position=figure.to_local(head.to_global(head.get_bone_global_pose(head_index).origin))+UP*.095
	match phase:
		Phase.SEATED:
			_reveal((1.-smoothstep(31.,47.,dist))*smoothstep(0.,.86,elapsed))
			figure.position.y=seat.y-.49+.012*sin(elapsed*1.72)
			wait-=dt
			if wait<=0. and dist<22.:
				voice.position=seat
				voice.stream=preload("res://assets/audio/act1/bath_spirit/spirit_wet_step.wav")
				voice.pitch_scale=.72
				voice.volume_db=-15.
				voice.play()
				_waves(seat)
				wait=5.1+.84*sin(elapsed)
			# Allow a long glimpse from shore. A sprint past the watcher
			# still triggers the descent, even with the camera turned away.
			var facing=-w.camera.basis.z.dot(to_seat.normalized())
			if dist<21. and facing>.85:
				seen+=dt
			else:
				seen=maxf(0.,seen-dt*.5)
			if dist<10.9 or (seen>=1.35 and dist<14.):
				player.pause()
				voice.stop()
				_phase(Phase.DIVE)
		Phase.DIVE:
			var u=clampf(elapsed/.29,0.,1.)
			figure.position.y=seat.y-.49-1.42*u*(.48+.52*u)
			veil.rotation.x=.14*u
			if elapsed>=.29:
				figure.hide()
				splash.impact(seat)
				_waves(seat)
				_phase(Phase.SUBMERGED)
		Phase.SUBMERGED:
			halo.light_energy=.78*(1.-smoothstep(.0,1.08,elapsed))
			if elapsed>2.42:
				rear=eye+w.camera.basis.z*2.6-w.camera.basis.x*1.35
				laugh.position=rear
				laugh.play()
				_phase(Phase.GONE)
		Phase.GONE:
			if elapsed>3.: laugh.volume_db=move_toward(laugh.volume_db,-60.,dt*19.)
