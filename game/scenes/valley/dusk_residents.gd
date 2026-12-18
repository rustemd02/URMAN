extends Node

# A single orthographic atlas for every house, independent of player FOV.
var view := SubViewport.new()
var actors: Array[Node3D] = []
var materials: Array[ShaderMaterial] = []
var players: Array[AnimationPlayer] = []
var delayed := Vector3.ZERO
var following := Vector3.ZERO
var engaged := false
var clock := 0.0
var elapsed := 0.0
var sleeping_body: MeshInstance3D

func _ready() -> void:
	view.size = Vector2i(768,384)
	view.own_world_3d = true
	view.transparent_bg = true
	view.render_target_update_mode = SubViewport.UPDATE_ONCE
	add_child(view)
	var camera := Camera3D.new()
	camera.projection = Camera3D.PROJECTION_ORTHOGONAL
	camera.size = 2.0
	camera.position = Vector3(0,1,3)
	view.add_child(camera)
	camera.current = true
	var mask := StandardMaterial3D.new()
	mask.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	mask.albedo_color = Color.BLACK
	for i in 2:
		var who := "Gulsina" if i==0 else "Mansur"
		var actor: Node3D = load("res://assets/third_party/rocketbox/"+who+".glb").instantiate()
		view.add_child(actor)
		actors.append(actor)
		actor.position.x = -1.0 if i==0 else 1.0
		actor.rotation.y = 1.22 if i==0 else -1.36
		actor.scale = Vector3.ONE*(1.65/(1.745 if i==0 else 1.819))
		for mesh in actor.find_children("*","MeshInstance3D",true,false):
			mesh.visible = not "LOD0" in mesh.name and not "Bench" in mesh.name
			if "FaceEyes" in mesh.name and mesh.visible:
				# Only the face survives the backlight. Keep the actual eye
				# sockets and brows in the actor texture rather than eye lights.
				var face := StandardMaterial3D.new()
				face.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
				var src := mesh.mesh.surface_get_material(0) as BaseMaterial3D
				if src:
					face.albedo_texture = src.albedo_texture
				face.albedo_color = Color.WHITE if face.albedo_texture else Color.BLACK
				mesh.material_override = face
			else:
				mesh.material_override = mask
			mesh.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
		var anim := actor.find_child("AnimationPlayer",true,false) as AnimationPlayer
		var clip := who+("_Talk" if i==0 else "_Idle")
		if anim and anim.has_animation(clip):
			var lib := AnimationLibrary.new()
			var action: Animation = anim.get_animation(clip).duplicate()
			action.loop_mode = Animation.LOOP_LINEAR
			lib.add_animation("cycle",action)
			anim.add_animation_library("shadow",lib)
			anim.play("shadow/cycle")
			players.append(anim)

	_sleeping_cat(mask)

func _sleeping_cat(mask:Material) -> void:
	# The centre of the residents' offscreen viewport has 1 m of unused
	# space between the two figures. Pose the yard cat there, paws tucked.
	var cat:Node3D=preload("res://assets/generated/babai_cat.glb").instantiate()
	view.add_child(cat)
	cat.position=Vector3(0,.39,0)
	cat.rotation.y=PI*.5
	for part in cat.find_children("*","MeshInstance3D",true,false):
		part.material_override=mask
		part.cast_shadow=GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
		match part.name:
			"CatBody":
				sleeping_body=part
				part.position.y=-.126
				part.rotation.x=.25
			"CatHead":
				part.position=Vector3(.013,.084,.144)
				part.rotation=Vector3(.17,-.87,-.11)
			"CatEyes":
				part.hide()
			"CatTail":
				part.position=Vector3(-.07,.04,-.211)
				part.rotation=Vector3(1.86,.05,.13)
			_:
				var front=part.position.z>0.
				part.position.y=.055
				part.rotation.x=-1.41 if front else -1.03
				part.scale.y=.74

func _process(dt: float) -> void:
	elapsed += dt
	if elapsed < 0.05:
		return
	var w = get_parent()
	var dread: float = clampf(w.dread,0.0,1.0) if w.comb_taken else 0.0
	var engaged_now := dread > 0.0
	if engaged_now or engaged:
		if not engaged:
			delayed = w.camera.global_position
			following = delayed
		engaged = engaged_now
		# Two cascaded lags keep the residents staring at where you were.
		var alpha := 1.0-exp(-elapsed*5.2)
		delayed = delayed.lerp(w.camera.global_position,alpha)
		following = following.lerp(delayed,alpha)
		for mat in materials:
			mat.set_shader_parameter("dread",dread)
			mat.set_shader_parameter("watcher_target",following)
	var turn := smoothstep(0.0,0.64,dread)
	clock += elapsed
	sleeping_body.scale.y=1.+.015*sin(clock*2.71)
	elapsed = 0.0
	for player in players:
		player.speed_scale = 1.0-0.987*turn
	actors[0].rotation.y = lerpf(1.22+0.27*sin(clock*0.92),0.015*sin(clock),turn)
	actors[1].rotation.y = lerpf(-1.36+0.36*sin(clock*0.56),-0.012*sin(clock),turn)
	view.render_target_update_mode = SubViewport.UPDATE_ONCE
