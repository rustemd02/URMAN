extends "res://scenes/valley/valley.gd"

const HEART=Vector2(-25,38)
var tv_pos=Vector3.ZERO
var flames=[]
var flame_mesh=SphereMesh.new()
var clock_time=0.
var trails=[]
var moving_lamps=[]
const LANTERN=preload("res://assets/generated/summer_lantern.glb")

func _ready():
	_resolution(true)
	for unused in [atlas,hint,trip,car]: unused.free()
	rng.seed=18071994
	add_child(terrain_body)
	_daylight()
	_network()
	_grade()
	_models()
	_settle()
	_pond_walk()
	_woods()
	_far_shore()
	preload("dusk_windows.gd").apply(self)
	_landscape()
	for node in get_children():
		if node is MeshInstance3D and node.material_override is ShaderMaterial and node.material_override.shader.resource_path.ends_with("ground.gdshader"):
			node.material_override.set_shader_parameter("dusk",true)
	_publish()
	_controls()
	add_child(preload("dusk_pond.gd").new())
	add_child(preload("dusk_motion.gd").new())
	add_child(preload("dusk_audio.gd").new())
	print("Dusk | homes=",lots.size()," tv=",tv_pos," pier=",pier_start)

func _daylight(install=true):
	super._daylight(install)
	var sun=get_child(1)
	var env=get_child(2).environment
	sun.rotation_degrees=Vector3(-6,165,0)
	sun.light_energy=.42
	sun.light_color=Color("ff9856")
	sun.light_angular_distance=1.6
	var sky=env.sky.sky_material
	sky.set_shader_parameter("key_direction",sun.basis.z)
	sky.set_shader_parameter("sky_top",Color("273866"))
	sky.set_shader_parameter("sky_horizon",Color("db7551"))
	sky.set_shader_parameter("cloud_tint",Color("ac6277"))
	sky.set_shader_parameter("sun_angle",1.3)
	env.ambient_light_color=Color("94b6ed")
	env.ambient_light_energy=.19
	env.fog_light_color=Color("79849e")
	env.fog_density=.0028
	env.fog_sky_affect=.08
	env.glow_enabled=true
	env.glow_intensity=.75
	env.glow_bloom=.045
	env.glow_hdr_threshold=.98
	env.tonemap_exposure=.92
	env.volumetric_fog_enabled=true
	env.volumetric_fog_density=.005
	env.volumetric_fog_length=76.
	env.volumetric_fog_albedo=Color("9197b2")
	env.volumetric_fog_sky_affect=.08
	env.ssil_enabled=true
	get_viewport().use_taa=true
	get_viewport().screen_space_aa=Viewport.SCREEN_SPACE_AA_DISABLED

func _network():
	mask.fill(Color(10,10,0))
	_road(3.1,[Vector2(-20,94),Vector2(-24,69),Vector2(-19,41),Vector2(-23,12),Vector2(-15,-18)])
	_road(2.9,[Vector2(-15,-18),Vector2(-51,-14),Vector2(-73,9),Vector2(-77,48),Vector2(-61,80),Vector2(-20,94)])
	trails=[[Vector2(-15,-18),Vector2(-7,-41)],[Vector2(-73,9),Vector2(-99,-1)],[Vector2(-77,48),Vector2(-103,57)],[Vector2(-20,94),Vector2(-18,121)],[Vector2(-19,41),Vector2(26,46)]]
	for trail in trails: _stroke(trail[0],trail[1],1.3,false)

func _grade():
	heights.resize(SIDE*SIDE)
	for z in SIDE:
		for x in SIDE:
			heights[z*SIDE+x]=_natural(Vector2(x-HALF,z-HALF))
	for i in 2:
		var road=roads[i]
		for s in range(12,int(road.get_baked_length())-8,21):
			var q=road.sample_baked(s)
			for side in [-1,1]:
				var f=(road.sample_baked(s+1)-road.sample_baked(s-1)).normalized().orthogonal()*side
				var p=q-f*9.95
				if _field(p).r<7.4 or _field(p).g<9.5 or _at(p)<.1: continue
				var clear=true
				for l in lots:
					if l.p.distance_to(p)<20.5: clear=false
				if not clear: continue
				lots.append({"p":p,"front":f})
				_pad(p,8.3)
				var drive=p+f.orthogonal()*5.6
				_stroke(drive,drive+f*13,1.42,false)
				_stroke(p+f*4,drive+f*4,.76,false)

func _settle():
	var mat=StandardMaterial3D.new()
	mat.emission_enabled=true
	mat.emission=Color("ffac4f")
	mat.emission_energy_multiplier=7.
	flame_mesh.material=mat
	pieces["ember"]=flame_mesh
	for i in lots.size():
		var p=lots[i].p
		var f=lots[i].front
		var side=f.orthogonal()
		var angle=atan2(f.x,f.y)
		var key="hero" if i%3==0 else "house"
		_place(key,p-side*1.1,angle,9.3/maxf(bounds[key].size.x,bounds[key].size.z),true)
		var shed="barn" if i%2 else "shed"
		_place(shed,p+side*5.7-f*5.6,angle,4.7/maxf(bounds[shed].size.x,bounds[shed].size.z),true)
		var edge=p+f*7.5
		var paint=COLORS[i%COLORS.size()]
		edge=preload("dusk_fences.gd").build(self,i,edge,side,f,paint)
		_tree(p-side*7.-f*4,11.)
		_place("logs",p-side*7+f*1,angle,.82)
		for j in 9:
			_place("bush",edge+side*(j*1.32-7.9)-f*.8,j,rng.randf_range(.62,1.16))
		_lantern(_point(edge+side*3.6,1.285),i)
		var walk=p+side*5.6
		for j in 8:
			var step=walk+f*(3.7+j*.44)
			_box(_point(step,.02),Vector3(1.11,.075,.405),"988474" if j%2 else "856f59",Basis(UP,angle))
		for k in [-1,1]:
			var stile=edge+side*(5.6+2*k)
			_box(_point(stile,1.05),Vector3(.09,.058,.17),"3c3128",Basis(UP,angle))
		if i%3==0:
			var post=edge+side*7.6
			_box(_point(post,1.21),Vector3(.13,2.42,.13),"654638")
			_box(_point(post-side*.25,2.32),Vector3(.74,.11,.13),"473128",Basis(UP,angle))
			_pendant(post-side*.5)
	for i in 4:
		var end=trails[i][1]
		var side=(end-trails[i][0]).normalized().orthogonal()
		_fence(end-side*3.5,end+side*3.5,"675345",1.36,false)
		for j in 8: _tree(end+side*(j-4)*1.5+(end-trails[i][0]).normalized()*3,13.+j*.7)
	preload("dusk_gardens.gd").build(self)

func _verge():
	preload("dusk_verge.gd").build(self)

func _light(p,r,e):
	var light=OmniLight3D.new()
	light.position=p
	light.light_color=Color("ffab55")
	light.light_energy=e
	light.omni_range=r
	light.distance_fade_enabled=true
	light.distance_fade_begin=28.
	light.distance_fade_length=16.
	light.light_volumetric_fog_energy=.42
	add_child(light)
	return light

func _lantern(base,i):
	_box(base-UP*.09,Vector3(.25,.22,.25),"594023")
	var lantern=LANTERN.instantiate()
	lantern.position=base
	add_child(lantern)
	var lamp=_light(base+UP*.18+Vector3(.17,0,.14),5.8,1.8)
	lamp.light_color=Color("ff8e36") if i%2 else Color("ffc46e")
	lamp.shadow_enabled=base.distance_to(_point(Vector2(-20,84)))<32.
	lamp.shadow_bias=.046
	lamp.shadow_normal_bias=.34
	lamp.light_size=.07
	flames.append(lamp)

func _woods():
	for i in 1020:
		var p=HEART+Vector2.from_angle(rng.randf_range(0,TAU))*rng.randf_range(27,139)
		if _field(p).r<8 or _field(p).g<2 or _at(p)<WATER+.4 or p.distance_to(POND)<64: continue
		var clear=true
		for lot in lots:
			if p.distance_to(lot.p)<12: clear=false
		if not clear: continue
		_tree(p,rng.randf_range(8,21),i%4!=0)
		if p.distance_to(HEART)<95: _solid(_point(p,2),Vector3(.38,4.6,.38))
		if i%3==0: _place("bush",p+Vector2.ONE,i,1.2)

func _controls():
	mode=1
	add_child(driver)
	var col=CollisionShape3D.new()
	col.shape=CapsuleShape3D.new()
	col.shape.radius=.29
	col.shape.height=1.77
	col.position.y=.89
	driver.add_child(col)
	driver.floor_snap_length=.38
	driver.position=_point(Vector2(-23,86),.06)
	add_child(camera)
	camera.current=true
	yaw=-.42
	camera.fov=61
	camera.far=350
	camera.position=driver.position+UP*1.63
	Input.mouse_mode=Input.MOUSE_MODE_CAPTURED

func _resolution(ultra):
	get_window().content_scale_mode=Window.CONTENT_SCALE_MODE_VIEWPORT
	get_window().content_scale_aspect=Window.CONTENT_SCALE_ASPECT_KEEP
	get_window().content_scale_size=Vector2i(3840,2160) if ultra else Vector2i(1920,1080)

func _input(ev):
	if ev is InputEventKey and ev.pressed and not ev.echo and ev.physical_keycode==KEY_F4:
		_resolution(get_window().content_scale_size.x<3840)
	if ev is InputEventKey and ev.pressed and ev.physical_keycode==KEY_ESCAPE:
		Input.mouse_mode=Input.MOUSE_MODE_VISIBLE
	if ev is InputEventMouseButton: Input.mouse_mode=Input.MOUSE_MODE_CAPTURED
	if ev is InputEventMouseMotion and Input.mouse_mode==Input.MOUSE_MODE_CAPTURED:
		yaw-=ev.relative.x*.002
		pitch=clampf(pitch-ev.relative.y*.002,-1.45,1.45)

func _safe(p:Vector2):
	return p.distance_to(HEART)<111 and (_on_pier(p) or _at(p)>WATER+.21)

func _physics_process(dt):
	clock_time+=dt
	for item in moving_lamps:
		var gust=sin(clock_time*1.1+item.position.x)*.012
		item.apply_torque(Vector3(0,0,gust))
	for i in flames.size():
		flames[i].light_energy=2.3+.16*sin(clock_time*9+i)+.09*sin(clock_time*17.3+i*8)

func _models():
	super._models()
	var pine=preload("res://assets/models/act1/urman_winter_pine_meshy_v1.glb").instantiate()
	var mesh=pine.find_child("WinterPine_LOD1",true,false).mesh.duplicate()
	var foliage=ShaderMaterial.new()
	foliage.shader=preload("dusk_pine.gdshader")
	foliage.set_shader_parameter("needles",preload("res://assets/models/act1/urman_winter_pine_meshy_v1_texture_0.png"))
	foliage.set_shader_parameter("detail",preload("res://assets/models/act1/urman_winter_pine_meshy_v1_normal.png"))
	mesh.surface_set_material(0,foliage)
	pieces["needles"]=mesh
	bounds["needles"]=mesh.get_aabb()
	pine.free()
	_catalog("../photoworlds/W02/summer-willow-near-2k-v1",{"willow":"SummerWillow_LOD0"},true)
	var grain=ShaderMaterial.new()
	grain.shader=preload("dusk_wood.gdshader")
	grain.set_shader_parameter("planks",load(PAINT+"weathered_wood_boards_albedo.png"))
	grain.set_shader_parameter("old",load(PAINT+"weathered_wood_boards_v4_albedo.png"))
	grain.set_shader_parameter("grain_normal",preload("res://assets/materials/act1/painted_palisadnik_pbr_v1/normal.png"))
	unit.material=grain

func _tree(p:Vector2,h:float,wood=false):
	if p.distance_to(HEART)>146: return
	if _field(p).r<1.6 or _field(p).g<.8: return
	var key="needles" if wood or p.distance_to(HEART)>80 else "willow"
	_place(key,p,rng.randf_range(0,TAU),h/bounds[key].size.y)

func _pendant(p):
	var hook=_point(p,2.1)
	_box(hook+UP*.11,Vector3(.11,.24,.11),"564233")
	var body=RigidBody3D.new()
	body.position=hook-UP*.166
	body.mass=.72
	body.angular_damp=.7
	var mesh=LANTERN.instantiate()
	mesh.position.y=-.166
	body.add_child(mesh)
	var shape=CollisionShape3D.new()
	shape.shape=CapsuleShape3D.new()
	shape.shape.radius=.092
	shape.shape.height=.32
	body.add_child(shape)
	add_child(body)
	var joint=PinJoint3D.new()
	joint.position=hook
	add_child(joint)
	joint.node_a=joint.get_path_to(body)
	body.apply_impulse(Vector3(.045,0,.03))
	moving_lamps.append(body)
	var glow=_light(body.position,4.,1.62)
	glow.reparent(body)

func _far_shore():
	# Dark crowns break the distant ridge above the low fog bank.
	var local=RandomNumberGenerator.new()
	local.seed=1338
	for j in 470:
		var theta=local.randf_range(-1.48,1.48)
		var p=POND+Vector2.from_angle(theta)*local.randf_range(68,119)
		if _at(p)<WATER+.4: continue
		var h=local.randf_range(9.,19.)+sin(theta*8.)*2.
		_place("needles",p,local.randf_range(0,TAU),h/bounds["needles"].size.y)
	for sign_z in [-1,1]:
		for i in 190:
			var p=pier_start+Vector2(local.randf_range(-1.,3.),sign_z*local.randf_range(1.7,7.))
			if _at(p)<WATER-.9: continue
			var foot=_point(p,-.04)
			var tip=foot+Vector3(local.randf_range(-.23,.23),local.randf_range(.57,1.34),.09)
			_beam(foot,tip,.017,"737338")
			if i%6==0: _box(tip+UP*.095,Vector3(.053,.19,.053),"563523")
	var warm=_light(Vector3(pier_start.x+.21,WATER+1.23,pier_start.y+1.03),4.,1.4)
	warm.light_color=Color("ff993b")
	var lantern=LANTERN.instantiate()
	lantern.position=Vector3(pier_start.x,_at(pier_start)+.315,pier_start.y+1.06)
	add_child(lantern)
