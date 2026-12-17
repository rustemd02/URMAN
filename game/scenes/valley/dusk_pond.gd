extends Node3D
const UP=Vector3.UP

# The player always owns the camera. Once the dive starts the encounter
# continues even when the player turns around or runs back up the bank.
enum Phase { WAITING, SEATED, TURN, DIVE, SUBMERGED, GONE }
var phase=Phase.WAITING
var elapsed=0.
var seen=0.
var lake=ShaderMaterial.new()
var wait=0.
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
	seat=Vector3(tip.x-2.95,w._at(w.pier_start),tip.z+.94)
	var fog=FogVolume.new()
	fog.size=Vector3(140,12,126)
	fog.position=Vector3(105,w.WATER+2,43)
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
		m.material_override=ink
		m.cast_shadow=GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	player=actor.find_child("*AnimationPlayer*",true,false)
	head=actor.find_children("*","Skeleton3D",true,false)[0]
	head_index=head.find_bone("Head")
	player.play("Naila_Bench")
	player.advance(0.)
	player.speed_scale=.45
	figure.position=seat-UP*.46
	figure.rotation.y=.07
	figure.add_child(veil)
	# Tapered locks hang from the nape, trailing the arc at takeoff.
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
	halo.position=seat+Vector3(1.42,.84,.12)
	halo.omni_range=4.8
	halo.light_color=Color("8da5ac")
	halo.light_energy=0.
	halo.light_volumetric_fog_energy=2.
	add_child(halo)
	figure.hide()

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
	var to_seat=seat+UP*.75-eye
	var dist=to_seat.length()
	if phase==Phase.WAITING:
		if dist>23.: return
		figure.show()
		_phase(Phase.SEATED)
	if phase<=Phase.DIVE:
		veil.position=figure.to_local(head.to_global(head.get_bone_global_pose(head_index).origin))+UP*.095
	match phase:
		Phase.SEATED:
			halo.light_energy=.94*smoothstep(0.,2.,elapsed)
			wait-=dt
			if wait<=0. and dist<22.:
				voice.position=seat+Vector3(0,-.3,.57)
				voice.stream=preload("res://assets/audio/act1/bath_spirit/spirit_wet_step.wav")
				voice.pitch_scale=.76
				voice.play()
				_waves(voice.position)
				wait=4.6+.84*sin(elapsed)
			if dist<10. and -w.camera.basis.z.dot(to_seat.normalized())>.85: seen+=dt
			if dist<3.6 or (seen>.67 and dist<6.7):
				voice.position=seat
				voice.stream=preload("res://assets/audio/act1/foley/parquet/creak_01.wav")
				voice.pitch_scale=.68
				voice.play()
				player.play("Naila_Tension",.59)
				_phase(Phase.TURN)
		Phase.TURN:
			figure.rotation.y=lerpf(.07,-.82,smoothstep(.04,.73,elapsed))
			figure.position.y=seat.y-.46*(1.-smoothstep(.0,.63,elapsed))-.13*smoothstep(.69,.94,elapsed)
			if elapsed>.96: _phase(Phase.DIVE)
		Phase.DIVE:
			var t=elapsed
			var spin=1.96*smoothstep(0.,.78,t)
			figure.rotation=Vector3(spin,lerpf(-.82,.12,smoothstep(0.,.43,t)),0)
			# Ballistic trajectory of the hips; rotate about them, not the feet.
			var hips=seat+Vector3(.38*t,.77+2.35*t-4.905*t*t,3.55*t)
			figure.position=hips-figure.basis.y*.90
			veil.rotation.x=-spin*.67
			if hips.y<w.WATER+.26 and t>.46:
				var entry=Vector3(hips.x,w.WATER,hips.z+.47)
				splash.impact(entry)
				_waves(entry)
				rear=eye+w.camera.basis.z*2.6-w.camera.basis.x*1.35
				_phase(Phase.SUBMERGED)
		Phase.SUBMERGED:
			figure.position+=Vector3(.3,-5.7,1.6)*dt
			if elapsed>.21: figure.hide()
			halo.light_energy=.94*(1.-smoothstep(.15,1.4,elapsed))
			if elapsed>2.42:
				laugh.position=rear
				laugh.play()
				_phase(Phase.GONE)
		Phase.GONE:
			if elapsed>3.: laugh.volume_db=move_toward(laugh.volume_db,-60.,dt*19.)
