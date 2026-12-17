extends Node

# Shared two-room shadow atlas. One metre = 96 pixels, independent of FOV.
var view := SubViewport.new()
var actors: Array[Node3D] = []
var clock := 0.0
var elapsed := 0.0

func _ready() -> void:
	view.size = Vector2i(384,192)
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

func _process(dt: float) -> void:
	elapsed += dt
	if elapsed < 0.05:
		return
	clock += elapsed
	elapsed = 0.0
	actors[0].rotation.y = 1.22+0.27*sin(clock*0.92)
	actors[1].rotation.y = -1.36+0.36*sin(clock*0.56)
	view.render_target_update_mode = SubViewport.UPDATE_ONCE
