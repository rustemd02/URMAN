extends Node3D
# All dimensions in metres. Only the serving scene owns the countertop.
const CREAM="eee1bf"
const BLUE="457b79"
const DARK="244846"
const OAK="935b37"
const LEG="45342c"
const STEEL="a7aca1"
const MILK="fff0c8"
const WINDOW="70969d"
const CLOTH="c88259"
const WALL="dcd1b3"
const ROOF="485b59"
const PAVER="908f8a"
const TEX="res://assets/textures/painterly/"
const SURFACES={WALL:"aged_plaster_v3", OAK:"wood_bath_light_v1", ROOF:"roof_metal_v2", CLOTH:"fabric_chit_v1"}
var batches={}
var bulb
var shell=StaticBody3D.new()
var _staged_build := false
var _building_started := false
var _publish_keys=[]
# Distances from the finished floor to the surveyed verge, set before _ready.
var ramp_drop := .09
var plinth_depth := .42

func begin_staged_build():
	_staged_build=true

func _ready():
	if _staged_build: return
	_build_complete()
	if get_tree().current_scene==self:
		var visitor=Visitor.new()
		visitor.position=Vector3(0,.84,5.75)
		add_child(visitor)

func _build_complete():
	staged_begin_geometry()
	for step in staged_geometry_step_count(): staged_geometry_step(step)
	staged_begin_publish()
	for step in staged_publish_step_count(): staged_publish_step(step)
	staged_finish_publish()
	staged_add_interior()
	staged_add_serving()

func staged_begin_geometry():
	if _building_started: return
	_building_started=true
	shell.name="DiningRoomCollision"
	add_child(shell)
	_building_base()

func staged_geometry_step_count() -> int:
	return 16

func staged_geometry_step(step:int):
	if not _building_started or step<0 or step>=staged_geometry_step_count(): return
	if step<5:
		var first_i=-10+step*4
		_building_floor_batch(first_i,first_i+4)
	elif step==5:
		_building_walls()
	elif step==6:
		_kitchen_start()
	elif step==7:
		_kitchen_griddle()
	elif step==8:
		_kitchen_back_counter()
	elif step==9:
		_kitchen_shelves()
	elif step==10:
		_kitchen_finish()
	else:
		var tables=[[-1,2.25],[-1,5.34],[1,2.25],[1,5.34],[0,3.68]]
		var item=tables[step-11]
		var side=int(item[0])
		var z=float(item[1])
		var x=.57 if side==0 else (-3.70 if side<0 else 3.04)
		_table(x,z)
		if side!=0:
			_window(side,z)
			_pendant(x,z)

func staged_begin_publish():
	_publish_keys=batches.keys()

func staged_publish_step_count() -> int:
	return _publish_keys.size()

func staged_publish_step(step:int):
	if step<0 or step>=_publish_keys.size(): return
	_publish_batch(_publish_keys[step])

func staged_finish_publish():
	batches.clear()
	_publish_keys.clear()

func staged_add_interior():
	var interior=preload("cafe.gd").new()
	interior.name="CafeInterior"
	if _staged_build: interior.begin_staged_build()
	add_child(interior)

func staged_add_serving():
	var service=preload("serving.gd").new()
	service.name="LunchService"
	if _staged_build: service.begin_staged_build()
	add_child(service)

func finish_staged_build():
	_staged_build=false

# F6 inspection only. Instancing the asset never takes the campaign camera.
class Visitor extends CharacterBody3D:
	var eye=Camera3D.new()
	func _ready():
		var body=CollisionShape3D.new()
		body.shape=CapsuleShape3D.new()
		body.shape.radius=.24
		body.shape.height=1.68
		add_child(body)
		eye.position.y=.79
		eye.fov=65
		var env=Environment.new()
		env.background_mode=Environment.BG_COLOR
		env.background_color=Color("1a273c")
		env.ambient_light_source=Environment.AMBIENT_SOURCE_COLOR
		env.ambient_light_color=Color("d9e3f3")
		env.ambient_light_energy=.23
		env.tonemap_mode=Environment.TONE_MAPPER_FILMIC
		eye.environment=env
		add_child(eye)
		eye.current=true
		Input.mouse_mode=Input.MOUSE_MODE_CAPTURED

	func _unhandled_input(event):
		if event is InputEventKey and event.keycode==KEY_ESCAPE:
			Input.mouse_mode=Input.MOUSE_MODE_VISIBLE
		if event is InputEventMouseButton and event.pressed:
			Input.mouse_mode=Input.MOUSE_MODE_CAPTURED
		if event is InputEventMouseMotion and Input.mouse_mode==Input.MOUSE_MODE_CAPTURED:
			rotate_y(-event.screen_relative.x*.0024)
			eye.rotation.x=clampf(eye.rotation.x-event.screen_relative.y*.0024,-1.45,1.45)

	func _physics_process(_dt):
		if Input.mouse_mode!=Input.MOUSE_MODE_CAPTURED: return
		var x=int(Input.is_physical_key_pressed(KEY_D))-int(Input.is_physical_key_pressed(KEY_A))
		var z=int(Input.is_physical_key_pressed(KEY_S))-int(Input.is_physical_key_pressed(KEY_W))
		velocity=basis*Vector3(x,0,z).normalized()*2.2
		velocity.y=-.4
		move_and_slide()
		position.z=minf(position.z,7.1)

func _box(x,y,z,a,b,c,finish,solid=false,yaw=0.,round_mesh=false):
	var p=Vector3(x,y,z)
	var size=Vector3(a,b,c)
	var axis=Basis(Vector3.UP,yaw)
	var key=finish+("o" if round_mesh else "b")
	if not batches.has(key): batches[key]=[]
	batches[key].append(Transform3D(axis.scaled_local(size),p))
	if solid:
		var col=CollisionShape3D.new()
		col.shape=BoxShape3D.new()
		col.shape.size=size
		col.transform=Transform3D(axis,p)
		shell.add_child(col)

func _publish():
	_publish_keys=batches.keys()
	for key in _publish_keys:
		_publish_batch(key)
	staged_finish_publish()

func _publish_batch(key):
	var finish=key.left(6)
	var mat=StandardMaterial3D.new()
	mat.albedo_color=Color(finish)
	mat.roughness=.37 if finish in [STEEL,BLUE,WINDOW] else .78
	if finish in [WALL,CREAM,BLUE,STEEL,"696459","b8ad96","cfc3a9",DARK,LEG]:
		var metal=finish==STEEL
		mat.albedo_texture=preload("enamel.png") if metal else preload("civic.png")
		mat.uv1_scale=Vector3(.44,.44,1)
		mat.uv1_offset=Vector3(.53 if metal else .03,.53,0)
		mat.metallic=.55 if metal else 0
	elif finish==PAVER:
		mat.albedo_texture=preload("civic.png")
		mat.uv1_scale=Vector3(.45,.11,1)
		mat.uv1_offset=Vector3(.02,.52+int(key.right(1))*.11,0)
	elif finish in SURFACES:
		mat.albedo_texture=load(TEX+SURFACES[finish]+"_albedo.png")
		mat.uv1_triplanar=true
		mat.uv1_scale=Vector3.ONE*.62
	if finish==WINDOW:
		mat.transparency=BaseMaterial3D.TRANSPARENCY_ALPHA
		mat.albedo_color.a=.24
	if finish==MILK:
		bulb=mat
		mat.emission_enabled=true
		mat.emission=Color("ffdb93")
		mat.emission_energy_multiplier=2.3
	var mesh=BoxMesh.new()
	if key.ends_with("o"):
		mesh=CylinderMesh.new()
		mesh.height=1.
		mesh.radial_segments=20
	mesh.material=mat
	var node=MultiMeshInstance3D.new()
	node.multimesh=MultiMesh.new()
	node.multimesh.transform_format=MultiMesh.TRANSFORM_3D
	node.multimesh.mesh=mesh
	node.multimesh.instance_count=batches[key].size()
	for i in batches[key].size():
		node.multimesh.set_instance_transform(i,batches[key][i])
	if finish in [WINDOW,MILK]: node.cast_shadow=GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	add_child(node)

func _panel(x,z,width,depth):
	_box(x,1.725,z,width,3.45,depth,WALL,true)
	_box(x,.58,z,width+.015,1.16,depth+.015,BLUE)
	_box(x,1.16,z,width+.03,.062,depth+.03,CREAM)
	_box(x,.065,z,width+.035,.13,depth+.035,DARK)

func _building():
	_building_base()
	_building_floor_batch(-10,10)
	_building_walls()

func _building_base():
	_box(0,-.005-plinth_depth*.5,2.5,10.4,plinth_depth,10.2,"696459",true)

func _building_floor_batch(first_i:int,last_i:int):
	for i in range(first_i,last_i):
		for j in range(-5,15):
			var edge=i in [-10,9] or j in [-5,14]
			_box(i*.5+.25,-.011,j*.5+.25,.496,.022,.496,DARK if edge else ("b8ad96" if (i+j)%2 else "cfc3a9"))

func _building_walls():
	_panel(0,-2.5,10.4,.2)
	_box(0,3.56,2.5,10.5,.22,10.4,CREAM,true)
	_box(0,3.74,2.5,11.06,.16,10.94,ROOF)
	_box(0,3.58,2.5,11.09,.12,10.97,BLUE)
	_box(0,3.46,2.5,11.05,.12,10.91,CREAM)
	for side in [-1,1]:
		_panel(5.1*side,-.715,.2,3.37)
		_panel(5.1*side,3.795,.2,.53)
		_panel(5.1*side,7.01,.2,.78)
		for a in [-1,1]:
			_panel(2.94*side+a*1.71,7.5,1.1,.2)
		for y in [.47,2.98]:
			_box(2.94*side,y,7.5,2.32,.94,.2,WALL,true)
		_box(2.94*side,1.88,7.5,2.32,1.94,.04,WINDOW,true)
		_box(.68*side,1.2,7.5,.105,2.4,.24,OAK,true)
		_box(1.71*side,1.52,8.85,.092,3.04,.092,DARK,true)
		_box(1.71*side,.22,8.85,.22,.44,.22,STEEL,true)
		_box(4.85*side,1.77,7.71,.105,3.54,.105,ROOF,false,0,true)
		_box(1.33*side,1.91,7.66,.35,.47,.12,MILK)
	_box(0,2.92,7.5,1.36,1.06,.2,WALL,true)
	_box(0,2.38,7.5,1.45,.12,.26,OAK)
	_box(0,3.02,8.27,3.86,.14,1.58,ROOF)
	_box(0,2.95,9.04,3.9,.13,.09,CREAM)
	_box(0,-.005-plinth_depth*.5,8.34,3.95,plinth_depth,1.56,"928571",true)
	if get_parent()!=get_tree().root:
		_approach()
	_box(0,.01,7.04,1.46,.025,.62,LEG)
	_entry()
	_light(Vector3(0,2.65,8.3),1.2,4.)

var entrance=AnimatableBody3D.new()
var door_speed=0.
var door_open=false

func _entry():
	for k in [-1,1]:
		var x=1.69*k
		_box(x,1.48,8.21,.055,2.9,1.29,WINDOW,true)
		_box(x,.39,8.21,.11,.78,1.29,DARK)
		for z in [7.62,8.21,8.81]:
			_box(x,1.47,z,.127,2.94,.085,DARK,true)
		for y in [.8,2.28,2.91]:
			_box(x,y,8.21,.132,.096,1.34,DARK)
		_box(k*1.178,1.47,8.85,.953,2.92,.062,WINDOW,true)
		_box(k*1.178,.385,8.85,.953,.77,.13,DARK)
		for y in [.79,2.28,2.91]:
			_box(k*1.178,y,8.85,1.02,.105,.15,DARK)
		for u in [.703,1.18,1.66]:
			_box(k*u,1.47,8.85,.089,2.93,.137,DARK,true)
		_box(k*.722,1.18,7.344,.116,2.36,.134,DARK)
		_box(k*.774,1.24,7.276,.028,2.48,.026,OAK)
		for n in 3:
			_box(k*(.87+.31*n),.408,8.919,.251,.51,.024,BLUE)
	_box(0,2.59,8.85,1.36,.58,.056,WINDOW,true)
	for y in [2.28,2.91]:
		_box(0,y,8.85,1.38,.111,.145,DARK)
	_box(0,2.394,7.334,1.57,.156,.142,DARK)
	_box(0,2.49,7.31,1.69,.062,.21,OAK)
	_box(0,2.652,8.22,.264,.217,.264,MILK,false,0,true)
	_box(0,2.838,8.22,.075,.183,.075,STEEL,false,0,true)
	entrance.name="GlazedEntrance"
	entrance.position=Vector3(-.65,.018,7.57)
	entrance.sync_to_physics=false
	add_child(entrance)
	var hit=CollisionShape3D.new()
	hit.shape=BoxShape3D.new()
	hit.shape.size=Vector3(1.295,2.26,.072)
	hit.position=Vector3(.648,1.13,0)
	entrance.add_child(hit)
	var wood=StandardMaterial3D.new()
	wood.albedo_texture=preload("dusk_wood.png")
	wood.uv1_scale=Vector3(.46,.46,1)
	wood.uv1_offset=Vector3(.52,.02,0)
	wood.albedo_color=Color("49806e")
	wood.roughness=.41
	var glazing=StandardMaterial3D.new()
	glazing.transparency=BaseMaterial3D.TRANSPARENCY_ALPHA
	glazing.albedo_color=Color(.48,.65,.77,.18)
	glazing.roughness=.12
	var metal=StandardMaterial3D.new()
	metal.albedo_texture=preload("civic.png")
	metal.uv1_offset=Vector3(.52,.52,0)
	metal.uv1_scale=Vector3(.46,.46,1)
	metal.metallic=.63
	metal.roughness=.25
	_leaf(Vector3(.65,1.48,0),Vector3(1.18,1.45,.017),glazing)
	_leaf(Vector3(.65,.39,0),Vector3(1.26,.74,.056),wood)
	for x in [.054,.65,1.246]:
		_leaf(Vector3(x,1.132,0),Vector3(.092,2.26,.098),wood)
	for y in [.08,.769,1.844,2.2]:
		_leaf(Vector3(.65,y,0),Vector3(1.29,.109,.094),wood)
	for x in [.35,.95]:
		_leaf(Vector3(x,.41,0),Vector3(.405,.448,.081),wood)
	for k in [-1,1]:
		_leaf(Vector3(1.176,1.13,k*.121),Vector3(.027,.326,.032),metal)
		for y in [.982,1.278]:
			_leaf(Vector3(1.176,y,k*.066),Vector3(.033,.035,.126),metal)

func _leaf(p,size,finish):
	var piece=MeshInstance3D.new()
	piece.mesh=BoxMesh.new()
	piece.mesh.size=size
	piece.material_override=finish
	entrance.add_child(piece)
	piece.position=p

func _entrance_in_range(eye:Vector3, held:bool) -> bool:
	var dz=eye.z-7.57
	return absf(eye.x)<(1.56 if held else 1.12) and dz> (-2.15 if held else -1.65) and dz<(3.27 if held else 2.85) and absf(eye.y-1.6)<1.9

func restore_entrance(feet:Vector3):
	# The load camera can still be looking at the old session. Use the
	# saved visitor and clear the swing immediately, without advancing time.
	if not _entrance_in_range(to_local(feet) + Vector3.UP*1.6, false): return
	door_open=true
	door_speed=0.
	entrance.rotation.y=-PI/2

func _physics_process(dt):
	var camera=get_viewport().get_camera_3d()
	if not camera: return
	door_open=_entrance_in_range(to_local(camera.global_position), door_open)
	var target=-PI/2 if door_open else 0.
	if entrance.rotation.y==target and door_speed==0.: return
	var h=minf(dt,.032)
	door_speed+=((target-entrance.rotation.y)*87.-door_speed*17.)*h
	var angle=clampf(entrance.rotation.y+door_speed*h,-PI/2,0.)
	if absf(angle-target)<.001:
		angle=target
		door_speed=0.
	entrance.rotation.y=angle

func _window(side,z):
	var x=5.1*side
	_box(x,.42,z,.2,.84,2.56,BLUE,true)
	_box(x,3.15,z,.2,.6,2.56,WALL,true)
	_box(x,1.59,z,.045,1.5,2.56,WINDOW,true)
	for k in [-1,1]:
		_box(x,2.585,z+k*.925,.045,.49,.71,WINDOW,true)
	for k in [-1.24,-.57,.57,1.24]:
		_box(x,1.845,z+k,.17,2.02,.08,CREAM)
	for y in [.85,2.34,2.83]:
		_box(x,y,z,.17,.075,2.56,CREAM)
	_box(4.99*side,.865,z,.49,.063,2.65,CREAM)
	_box(4.86*side,2.98,z,.043,.043,2.89,OAK)
	for i in 15:
		_box(4.82*side,.43,z-.72+i*.102,.15,.61,.077,CREAM)
	_box(4.82*side,.58,z,.1,.087,1.66,STEEL)
	_box(4.82*side,.37,z,.1,.087,1.66,STEEL)
func _table(x,z):
	_box(x,.736,z,1.53,.063,.87,OAK)
	var top=CollisionShape3D.new()
	top.shape=BoxShape3D.new()
	top.shape.size=Vector3(1.54,.12,.88)
	top.position=Vector3(x,.741,z)
	shell.add_child(top)
	_box(x,.776,z,1.49,.018,.83,CREAM)

	for i in [-1,1]:
		for j in [-1,1]:
			_box(x+i*.65,.35,z+j*.33,.064,.7,.064,LEG,true)
			if x<0:
				if i==1: _box(x,.21,z+.83*j,1.6,.41,.41,LEG,true)
				continue
			var cx=x+i*.41
			var cz=z+j*.72
			var seat=CollisionShape3D.new()
			seat.shape=CylinderShape3D.new()
			seat.shape.radius=.215
			seat.shape.height=.45
			seat.position=Vector3(cx,.225,cz)
			shell.add_child(seat)
			var back=CollisionShape3D.new()
			back.shape=BoxShape3D.new()
			back.shape.size=Vector3(.4,.45,.065)
			back.position=Vector3(cx,.675,cz+j*.185)
			shell.add_child(back)
	_box(x,.824,z+.16,.17,.063,.065,DARK)
	_box(x,.891,z+.16,.145,.081,.029,"fffae7")

func _kitchen():
	_kitchen_start()
	_kitchen_griddle()
	_kitchen_back_counter()
	_kitchen_shelves()
	_kitchen_finish()

func _kitchen_start():
	_box(0,.422,0,5.12,.844,.92,BLUE,true)
	_box(0,.882,0,5.2,.076,1.,STEEL,true)
	_box(0,.077,.467,5.14,.154,.03,DARK)

func _kitchen_griddle():
	for i in range(-12,13):
		_box(i*.201,.48,.472,.181,.614,.026,"679992")

func _kitchen_back_counter():
	_box(0,.455,-1.99,5.72,.91,.76,CREAM,true)
	_box(0,.94,-1.99,5.79,.06,.81,STEEL)

func _kitchen_shelves():
	for i in range(-5,6):
		_box(i*.51,.51,-1.597,.494,.7,.03,"85a49a")
		_box(i*.51,.756,-1.557,.224,.036,.048,STEEL)
	for side in [-1,1]:
		var x=side*1.99
		_box(x,1.66,-2.19,1.33,.06,.4,OAK)
		for i in 5:
			var u=x-.5+i*.25
			_box(u,1.846,-2.14,.185,.31,.185,CREAM,false,0,true)
			_box(u,2.01,-2.14,.19,.04,.19,[BLUE,"9e4532","70794f","936739",DARK][i],false,0,true)
		_box(x,1.,-1.91,.54,.055,.49,DARK)
		_box(x,2.94,-1.38,1.56,.082,.18,MILK)

func _kitchen_finish():
	_box(-3.65,1.02,-1.96,.95,2.04,.78,CREAM,true)
	_box(-3.65,1.47,-1.56,.93,.039,.045,STEEL)
	_box(-3.34,1.13,-1.52,.04,.44,.07,LEG)
	_light(Vector3(0,2.91,-.6),2.1,5.)

func _pendant(x,z):
	var pool=SpotLight3D.new()
	pool.position=Vector3(x,1.692 if x<0 else 1.893,z)
	pool.rotation.x=-PI/2
	pool.spot_angle=68.
	pool.spot_angle_attenuation=1.28
	pool.spot_range=3.35
	pool.light_color=Color("ffcc93")
	pool.light_energy=2.35
	pool.light_size=.094
	pool.shadow_enabled=x<0
	pool.shadow_bias=.021
	pool.shadow_normal_bias=.34
	pool.distance_fade_enabled=true
	pool.distance_fade_begin=7.
	pool.distance_fade_length=4.
	add_child(pool)
	var bounce=OmniLight3D.new()
	bounce.position=Vector3(x,1.32,z+.025)
	bounce.light_color=Color("ffb36b")
	bounce.light_energy=.56
	bounce.omni_range=2.28
	bounce.light_specular=.31
	add_child(bounce)

func _light(at,energy,radius):
	var lamp=OmniLight3D.new()
	lamp.position=at
	lamp.light_color=Color("ffdfa9")
	lamp.light_energy=energy
	lamp.omni_range=radius
	add_child(lamp)

# The world continues the grade beyond the last post on its terrain triangles.
func _approach():
	const RUN := 2.20
	const ROWS := 11
	var axis := Basis(Vector3.RIGHT, atan2(ramp_drop-.005, RUN))
	var length := Vector2(RUN,ramp_drop-.005).length()
	var center := Vector3(0, -(.005+ramp_drop)*.5, 9.11+RUN*.5)
	var ramp := CollisionShape3D.new()
	var shape := BoxShape3D.new()
	shape.size=Vector3(2.40,.12,length)
	ramp.shape=shape
	ramp.transform=Transform3D(axis,center-axis.y*.06)
	shell.add_child(ramp)
	var slab := axis.scaled_local(Vector3(.595,.12,length/ROWS-.002))
	for j in ROWS:
		var point := center+axis.z*length*((j+.5)/ROWS-.5)
		var key := PAVER+str(j%4)
		if not batches.has(key): batches[key]=[]
		for i in 4:
			batches[key].append(Transform3D(slab,point+Vector3.RIGHT*(i-1.5)*.60-axis.y*.06))
		for side in [-1,1]:
			_box(side*1.23,point.y-.14,point.z,.079,.38,RUN/ROWS,LEG,true)
			if j in [0,5,10]:
				_box(side*1.23,point.y+.416,point.z,.044,.86,.044,STEEL,true,0,true)
	for side in [-1,1]:
		var rail=MeshInstance3D.new()
		rail.mesh=BoxMesh.new()
		rail.mesh.size=Vector3(.069,.065,length)
		rail.transform=Transform3D(axis,center+Vector3(side*1.23,.87,0))
		var wood=StandardMaterial3D.new()
		wood.albedo_texture=preload("brick.png")
		wood.uv1_scale=Vector3(.46,.46,1)
		wood.uv1_offset=Vector3(.52,.02,0)
		rail.material_override=wood
		add_child(rail)
