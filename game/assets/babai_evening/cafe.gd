extends Node3D
const LINEN=preload("tea_house.png")
const TEA=preload("tea_set.png")
const B=preload("booth.png")
const F=preload("family.png")
const T=preload("trays.png")
const A=preload("brick.png")
const M=preload("enamel.png")
const W=preload("civic.png")
const SHAKER_PROFILE: Array[Vector2]=[
	Vector2(0,0),Vector2(.032,0),Vector2(.037,.005),Vector2(.041,.014),
	Vector2(.040,.054),Vector2(.031,.091),Vector2(.030,.099),Vector2(0,.099)
]
var materials={}
var hems=[]
var soup_pot
var pots=[]
var aimed_pot
var radio=AudioStreamPlayer3D.new()
var lid=Node3D.new()
var pies=[]
var target=""
var vents=[]
var windows=[]
var wiping
var last_mark=Vector2.ZERO
var drying=[]

var focused_vent
var breeze_clock=0.
const OUTSIDE=[
	preload("res://assets/audio/act1/foley/forest/wind_gust.wav"),
	preload("res://assets/audio/act1/sound_mood/dog_distant.wav"),
	preload("res://assets/audio/act1/village_life/shovel.wav")
]
var street_delay=7.

var canvas=CanvasLayer.new()
var prompt=Label.new()
var player:Node
var gamepad=false
var interact_hint="[E]"
var back_hint="[F]"
var tatar_ui=false
var tatar_dishes=false
var service=preload("booth_service.gd").new()
var opened=false
var lid_speed=0.
var lid_drag=false
var lid_goal=0.
var chosen_pie
var transferring=false
var amount=0
const Fabric=preload("cloth_motion.gd")
const DISH_LAYER=1<<18
var dishes=[]
var covers={}
var brews=[]
var arrangements=[]
var spills={}
var _staged_build := false
var _staged_pad_specs=[]
var _staged_pad_cursor := 0
var _staged_pad_state
var _build_wood
var _build_green
var _build_red
var _build_cushion
var _build_china
var _shaker_label_mesh: ArrayMesh
var _salt_paper: StandardMaterial3D
var _pepper_paper: StandardMaterial3D

func _pour(lip,lost,stream):
	var point=to_local(lip)
	var floor_y=0.
	var caught=false
	for dish in dishes:
		if not dish.has_meta("reservoir") or dish.global_basis.y.y<.97: continue
		var local=dish.to_local(lip)
		if local.y<.018 or Vector2(local.x,local.z).length()>.082: continue
		var pool=dish.get_meta("reservoir")
		var amount=float(dish.get_meta("volume"))
		var accepted=minf(.25-amount,lost)
		amount+=accepted
		dish.set_meta("volume",amount)
		pool.visible=true
		var fraction=amount/.25
		var diameter=.087+.071*sqrt(fraction)
		pool.scale=Vector3(diameter,.001,diameter)
		pool.position.y=.0035+.012*fraction
		floor_y=to_local(pool.global_position).y
		caught=true
		lost-=accepted
		point=dish.position+Vector3(local.x,0,local.z).normalized()*.087
		point.y=floor_y+.01
		break
	for film in covers:
		if lost<=.00001: break
		var delta=point-covers[film]
		if delta.y<.008 or abs(delta.x)>.775 or abs(delta.z)>.445: continue
		if not caught: floor_y=.798
		var drops=spills[film]
		var at=Vector2(delta.x,delta.z)
		var index=0
		for i in drops.size():
			var d=drops[i]
			index=i
			if d.z==0. or Vector2(d.x,d.y).distance_to(at)<maxf(.022,d.z): break
		var old=drops[index]
		if old.z>0.: at=Vector2(old.x,old.y).lerp(at,lost/(old.z*old.z/.017+lost))
		drops[index]=Vector3(at.x,at.y,minf(.18,sqrt(old.z*old.z+.017*lost)))
		spills[film]=drops
		film.set_shader_parameter("drops",drops)
		break
	point=to_local(lip)
	if point.y<=floor_y: return
	stream.position=point
	stream.position.y=(point.y+floor_y)*.5
	stream.scale=Vector3(.004,point.y-floor_y,.004)
	stream.show()

var last_pressure=PackedVector3Array()

func _press_film():
	var loads=PackedVector3Array()
	for dish in dishes:
		var shape=dish.get_node("DishShape").shape
		var bottom=dish.position.y-shape.height*.5
		var contact=1.-smoothstep(.004,.027,abs(bottom-.798))
		loads.append(Vector3(dish.position.x,dish.position.z,shape.radius*contact))
	if loads==last_pressure: return
	last_pressure=loads
	for film in covers:
		var center=covers[film]
		var local=PackedVector3Array()
		local.resize(20)
		var count=0
		for load_point in loads:
			if load_point.z<=0: continue
			var offset=load_point-Vector3(center.x,center.z,0.)
			if abs(offset.x)>.9 or abs(offset.y)>.58: continue
			local[count]=offset
			count+=1
			if count==local.size(): break
		film.set_shader_parameter("contacts",local)
		film.set_shader_parameter("contact_count",count)

var hand:RigidBody3D
var reach=0.
var grip
var sliding={}
var settling={}
var grip_point=Vector3.ZERO
var pressing=false
var picked=false
var previous_eye=Vector3.ZERO
var tray_places=[]
var snow_source
var snow_mask=0

func mat(tex,tile,rep=Vector2.ONE,r=.65):
	var key=[tex,tile,rep,r]
	if not materials.has(key):
		var m=ShaderMaterial.new()
		m.shader=preload("fabric.gdshader")
		m.set_shader_parameter("cloth",tex)
		m.set_shader_parameter("tile",Vector2(tile%2,tile>>1)*.5)
		m.set_shader_parameter("repeat_uv",rep)
		m.set_shader_parameter("shine",r)
		materials[key]=m
	return materials[key]

func obj(p,s,m,kind=0,parent=self):
	var unit=MeshInstance3D.new()
	var shape
	match kind:
		1:
			shape=SphereMesh.new()
			shape.radial_segments=16
			shape.rings=8
		2:
			shape=CylinderMesh.new()
			shape.height=1.
			shape.radial_segments=24
		3: shape=QuadMesh.new()
		_: shape=BoxMesh.new()
	unit.mesh=shape
	unit.material_override=m
	parent.add_child(unit)
	unit.position=p
	unit.scale=s
	return unit

func pane():
	var m=StandardMaterial3D.new()
	m.transparency=BaseMaterial3D.TRANSPARENCY_ALPHA
	m.albedo_color=Color(.84,.96,1,.075)
	m.roughness=.12
	m.metallic_specular=.8
	return m

func begin_staged_build():
	_staged_build=true

func _ready():
	if _staged_build: return
	_build_complete()

func _build_complete():
	for step in staged_build_step_count():
		while staged_build_step(step): pass

func staged_build_step_count() -> int:
	return 16

func staged_build_step(step:int) -> bool:
	match step:
		0: _build_materials()
		1: _build_table(-1,2.25,_staged_build)
		2: return _advance_pad_work()
		3: _build_table(-1,5.34,_staged_build)
		4: return _advance_pad_work()
		5: _front(-1)
		6: _build_table(1,2.25,_staged_build)
		7: _build_table(1,5.34,_staged_build)
		8: _build_table(1,3.68,_staged_build)
		9: _front(1)
		10: _build_photos()
		11: _counter()
		12: _configure_service()
		13: preload("hall.gd").build(self)
		14: preload("bentwood.gd").build(self)
		15: _finish_interior()
	return false

func _build_materials():
	_build_wood=mat(LINEN,3)
	_build_green=mat(A,1)
	_build_red=mat(B,2,Vector2.ONE,.33)
	_build_cushion=mat(LINEN,1,Vector2.ONE,.36)
	_build_china=mat(M,0)
	if _shaker_label_mesh==null:
		var sheet: Texture2D=preload("labels.png")
		_salt_paper=_crop(sheet,Vector2(.32,.018),Vector2(.36,.091)) as StandardMaterial3D
		_pepper_paper=_crop(sheet,Vector2(.265,.143),Vector2(.47,.091)) as StandardMaterial3D
		_shaker_label_mesh=_make_shaker_label_mesh()

func _make_shaker_label_mesh() -> ArrayMesh:
	# Both prints run left to right as seen from their respective seats.
	# Keep the 59 mm arc at mid-height and follow the shoulder at 54 mm.
	var t:=SurfaceTool.new()
	t.begin(Mesh.PRIMITIVE_TRIANGLES)
	var corners: Array[int]=[0,2,1,2,3,1]
	for face in 2:
		for band in range(3,5):
			var lower: Vector2=SHAKER_PROFILE[band]
			var upper: Vector2=SHAKER_PROFILE[band+1]
			for i in 16:
				for corner in corners:
					var u: float=(i+(corner & 1))/16.0
					var angle: float=face*PI+(u-.5)*(.059/.0402)
					var y: float=clampf(lower.y if corner<2 else upper.y,.0355,.0565)
					var radius: float=lerpf(lower.x,upper.x,inverse_lerp(lower.y,upper.y,y))+.0004
					t.set_uv(Vector2(u,(.0565-y)/.021))
					t.add_vertex(Vector3(sin(angle)*radius,y,cos(angle)*radius))
	t.generate_normals()
	t.index()
	return t.commit()

func _build_table(side:int,z:float,defer_pads:bool):
	var middle=z==3.68
	var x=.57 if middle else (-3.70 if side<0 else 3.04)
	var p=Vector3(x,.79,z)
	if not middle: _window_setting(side,z)
	if side<0: _tea_service(p+Vector3(.195,.011,.31))
	obj(p,Vector3(1.55,.012,.89),mat(LINEN,2,Vector2(1.6,.92),.78))
	var film=ShaderMaterial.new()
	film.shader=preload("pvc.gdshader")
	film.set_shader_parameter("relief",preload("pvc_height.png"))
	film.set_shader_parameter("window_x",side*5.055-x)
	covers[film]=p
	var drops=PackedVector3Array()
	drops.resize(8)
	spills[film]=drops
	film.set_shader_parameter("tea",TEA)
	film.set_shader_parameter("drops",drops)
	var cover=obj(p+Vector3.UP*.007,Vector3(1.553,.001,.893),film)
	cover.cast_shadow=GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	for k in [-1,1]:
		for axis in [0,1]:
			var anchor=Node3D.new()
			add_child(anchor)
			anchor.position=p+Vector3(.774*k,0,0) if axis==0 else p+Vector3(0,0,.444*k)
			anchor.rotation.y=k*PI/2 if axis==0 else (0 if k>0 else PI)
			_hanging_edge(anchor,.89 if axis==0 else 1.55)
		if side<0:
			obj(p+Vector3(0,-.56,k*.76),Vector3(1.62,.39,.51),_build_wood)
			var front_pos=p+Vector3(0,-.346,k*.75)
			var front_size=Vector3(1.64,.144,.55)
			var back_pos=p+Vector3(0,.019,k*.96)
			var back_size=Vector3(1.64,.694,.165)
			if defer_pads:
				_staged_pad_specs.append([front_pos,front_size,_build_cushion,0])
				_staged_pad_specs.append([back_pos,back_size,_build_cushion,k])
			else:
				_pad(front_pos,front_size,_build_cushion,0)
				_pad(back_pos,back_size,_build_cushion,k)
		var jar=p+Vector3(k*.066,.012,0)
		var first=get_child_count()
		_lathe(jar,SHAKER_PROFILE,_build_china)
		_lathe(jar,[[.031,.092],[.033,.095],[.033,.102],[.027,.108],[.018,.112],[0,.113]],mat(M,3,Vector2.ONE,.27))
		var paper:=MeshInstance3D.new()
		paper.mesh=_shaker_label_mesh
		paper.material_override=_salt_paper if k<0 else _pepper_paper
		paper.position=jar
		add_child(paper)
		_dish(first,jar+Vector3.UP*.056,.038,.112,.12,"Salt" if k<0 else "Pepper")
	var vase=p+Vector3(side*.415,.011,0)
	var first_part=get_child_count()
	_pitcher(vase,side)
	var pitcher=_dish(first_part,vase+Vector3.UP*.105,.071,.21,.76,"Pitcher")
	if side>0 or z<3.:
		var joint=Node3D.new()
		pitcher.add_child(joint)
		joint.position.y=.075
		var first_stem=get_child_count()
		_bouquet(vase)
		while get_child_count()>first_stem:
			get_child(first_stem).reparent(joint,true)
		arrangements.append([pitcher,joint,Vector3.ZERO,Vector3.ZERO])
	var slip=StandardMaterial3D.new()
	slip.albedo_texture=preload("breakfast.png")
	slip.roughness=.96
	slip.albedo_color=Color("c7b497")
	var sign=p+Vector3(-.326 if side<0 else 0.,.15,-.312)
	obj(sign-Vector3.UP*.136,Vector3(.08,.03,.225),_build_wood)
	for k in [-1,1]:
		var card=obj(sign+Vector3(.013*k,0,0),Vector3(.171,.256,1),slip,3)
		card.rotation.y=k*PI/2
		card.rotate_object_local(Vector3.RIGHT,-.087)
	for j in 8:
		obj(p+Vector3(0,.107,.146+j*.004),Vector3(.125,.109,.002),mat(W,2)).rotation.z=.035*(j-4)
	if middle: return
	var lamp=p+Vector3.UP*(1.044 if side<0 else 1.245)
	obj(lamp+Vector3.UP*.79,Vector3(.009,1.58,.009),_build_wood,2)
	_lathe(lamp,[[.012,.186],[.046,.186],[.048,.13],[.12,.114],[.195,.078],[.247,.026],[.267,-.052],[.267,-.067],[.262,-.067],[.261,-.05],[.239,.023],[.179,.073],[.114,.105],[.02,.12]],_build_red)
	obj(lamp+Vector3.UP*.151,Vector3(.099,.018,.099),mat(W,3),2)
	obj(lamp-Vector3.UP*.063,Vector3(.534,.012,.534),mat(W,3),2)
	var diffuser=get_parent().bulb.duplicate()
	diffuser.emission=Color("ffb563")
	diffuser.emission_energy_multiplier=.72
	diffuser.albedo_color=Color("ffd19c")
	var globe=obj(lamp-Vector3.UP*.084,Vector3(.329,.153,.329),diffuser,1)
	globe.cast_shadow=GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	for k in [-1,1]:
		var rod=Vector3(side*4.77,2.95,z+1.01*k)
		_drape(rod,k,side)
	obj(Vector3(4.81*side,2.95,z),Vector3(.026,2.828,.026),_build_wood,2).rotation.x=PI/2

func _build_photos():
	for i in 2:
		# One frame on each pier. The next bay is a window with a curtain.
		var photo=Vector3(-1.41 if i==0 else 1.41,1.83,7.36)
		obj(photo,Vector3(.6,.6,.049),_build_wood)
		obj(photo-Vector3.BACK*.029,Vector3(.535,.535,1),mat(F,i),3).rotation.y=PI

func _configure_service():
	add_child(service)
	service.configure(self)

func _finish_interior():
	_batch_fixed_props()
	if get_parent().get_parent()!=get_tree().root:
		snow_source=get_parent().get_parent().get_parent().find_child("AgentBSnow",true,false)
		if snow_source: snow_mask=snow_source.layers
	_staged_build=false

func _advance_pad_work() -> bool:
	if _staged_pad_state==null:
		if _staged_pad_cursor>=_staged_pad_specs.size(): return false
		var spec=_staged_pad_specs[_staged_pad_cursor]
		_staged_pad_state=_pad_begin(spec[0],spec[1],spec[2],spec[3])
	var completed=_pad_advance(_staged_pad_state)
	if completed:
		_staged_pad_state=null
		_staged_pad_cursor+=1
	var more=_staged_pad_state!=null or _staged_pad_cursor<_staged_pad_specs.size()
	if not more:
		_staged_pad_specs.clear()
		_staged_pad_cursor=0
	return more

func _front(side):
	var trim_axis=Vector3(side*2.94,3.396,7.798)
	var trim=mat(A,1)
	var x=side*2.94
	obj(trim_axis,Vector3(4.53,.14,.195),trim)
	for i in 12:
		obj(trim_axis+Vector3((i-5.5)*.371,-.095,-.046),Vector3(.097,.107,.177),trim)
	for j in 3:
		obj(Vector3(x,.087*j+.043,7.673),Vector3(4.49,.082,.132),mat(W,2,Vector2(4,.3)))
	for y in [.939,2.447,2.851]:
		obj(Vector3(x,y-.04,7.776),Vector3(2.32,.018,.052),trim)
	obj(Vector3(x,.935,7.828),Vector3(2.59,.062,.27),mat(W,2))
	for k in [-1,1]:
		obj(Vector3(side*1.72,1.46,8.85),Vector3(.121,2.94,.121),trim)
		obj(Vector3(x+k*.74,.503,7.694),Vector3(.018,.39,.01),trim)
		obj(Vector3(x+k*1.083,1.84,7.649),Vector3(.043,1.81,.128),trim)
		obj(Vector3(x+k*.586,2.62,7.71),Vector3(.104,.025,.042),mat(M,3))
		obj(Vector3(side*1.72,2.743,8.85),Vector3(.164,.133,.16),mat(W,2))
		obj(Vector3(side*1.72,2.51,8.64),Vector3(.07,.689,.084),trim).rotation.x=.74

	for a in [-1,1]:
		obj(Vector3(x+1.71*a,1.73,7.617),Vector3(1.1,3.46,.038),mat(A,0,Vector2(1.08,4.2)))
		obj(Vector3(x+a*1.18,1.88,7.64),Vector3(.143,2.05,.34),trim)
	for y in [.47,2.98]:
		obj(Vector3(x,y,7.62),Vector3(2.32,.94,.06),mat(A,0,Vector2(2.28,1.14)))
	for y in [.93,2.43,2.84]:
		obj(Vector3(x,y,7.66),Vector3(2.42,.09,.19),trim)
	obj(Vector3(x,1.88,7.63),Vector3(.081,1.95,.16),trim)
	obj(Vector3(x,.86,7.69),Vector3(2.68,.084,.53),mat(W,2))
	obj(Vector3(x,.512,7.66),Vector3(2.32,.398,.042),mat(A,2,Vector2(3,.51)))
	obj(Vector3(x,1.88,7.51),Vector3(2.32,1.94,.035),pane())
	for k in [-1,1]:
		_drape(Vector3(x+k*.91,2.966,7.25),k,1,true)
	obj(Vector3(x,2.966,7.25),Vector3(.026,2.69,.026),mat(LINEN,3),2).rotation.z=PI/2
	for y in [.91,2.43,2.86]:
		obj(Vector3(x,y,7.37),Vector3(2.42,.075,.093),mat(LINEN,3))
	obj(Vector3(x,1.88,7.37),Vector3(.071,1.95,.093),mat(LINEN,3))
	obj(Vector3(x,.872,7.266),Vector3(2.52,.059,.322),mat(LINEN,3))

func _counter():
	soup_pot=preload("stockpot.gd").new()
	soup_pot.build(self,0,Vector3(-2.01,.921,-.114))
	pots.append(soup_pot)
	for i in 2:
		var kitchen_pot=preload("stockpot.gd").new()
		kitchen_pot.build(self,i+1,Vector3(-1.32+.67*i,.921,-.114))
		pots.append(kitchen_pot)
		kitchen_pot.scale=Vector3.ONE*(1.09 if i==0 else .92)
	var metal=mat(M,3,Vector2.ONE,.26)
	var oak=mat(W,1)
	var china=mat(M,0)
	var glass=pane()
	var box=Vector3(2.94,1.08,.03)
	obj(box-Vector3.UP*.62,Vector3(.66,.92,.82),oak)
	obj(box,Vector3(.48,.32,.38),china)
	obj(box+Vector3.BACK*.193,Vector3(.478,.32,1),mat(F,3),3)
	obj(box+Vector3(0,-.077,.23),Vector3(.13,.027,.072),metal)
	for k in 4:
		var p=Vector3(-3.01,.92+k*.02,.068)
		if k==0: obj(p-Vector3.UP*.46,Vector3(.76,.92,.82),oak)
		tray_places.append(p)
		obj(p,Vector3(.53,.012,.357),china)
		obj(p+Vector3.UP*.007,Vector3(.51,.34,1),mat(T,k,Vector2.ONE,.26),3).rotation.x=-PI/2
		for side in [-1,1]:
			obj(p+Vector3(side*.26,.012,0),Vector3(.012,.022,.35),china)
			obj(p+Vector3(0,.012,side*.174),Vector3(.53,.022,.012),china)
		var sample=Vector3(3.45,.807,2.25 if k<2 else 5.34)
		sample.z+=.205 if k%2 else -.205
		sample.x=3.45
		obj(sample,Vector3(.45,.012,.3),china)
		obj(sample+Vector3.UP*.007,Vector3(.446,.298,1),mat(T,k,Vector2.ONE,.29),3).rotation.x=-PI/2
	var r=Vector3(1.23,1.267,7.127)
	obj(r-Vector3.UP*.709,Vector3(.78,1.116,.49),oak)
	obj(r,Vector3(.47,.303,.21),oak)
	obj(r-Vector3.BACK*.106,Vector3(.47,.3,1),_crop(F,Vector2(.016,.595),Vector2(.472,.352)),3).rotation.y=PI
	add_child(radio)
	radio.position=r
	radio.stream=preload("res://assets/audio/act1/radio/music-one.wav")
	radio.max_distance=9
	radio.volume_db=-12
	var c=Vector3(.105,.927,-.05)
	for k in [-1,1]:
		obj(c+Vector3(k*.36,.124,0),Vector3(.008,.24,.56),glass)
		for j in [-1,1]:
			obj(c+Vector3(k*.36,.122,.28*j),Vector3(.017,.242,.017),metal)
	obj(c+Vector3(0,.126,-.28),Vector3(.72,.25,.014),metal)
	obj(c+Vector3(0,.12,.28),Vector3(.72,.23,.007),glass)
	add_child(lid)
	lid.position=c+Vector3(0,.252,-.28)
	obj(Vector3(0,0,.28),Vector3(.735,.012,.565),glass,0,lid)
	for k in [-1,1]:
		obj(Vector3(.362*k,0,.28),Vector3(.022,.02,.57),metal,0,lid)
		obj(Vector3(.084*k,.023,.541),Vector3(.016,.044,.018),metal,0,lid)
	obj(Vector3(0,0,.56),Vector3(.741,.022,.019),metal,0,lid)
	obj(Vector3(0,.049,.54),Vector3(.21,.024,.028),oak,0,lid)
	obj(Vector3(0,0,0),Vector3(.029,.752,.029),metal,2,lid).rotation.z=PI/2
	var heat=OmniLight3D.new()
	add_child(heat)
	heat.position=c+Vector3(0,.185,-.11)
	heat.light_color=Color("ffbb76")
	heat.light_energy=.082
	heat.omni_range=.58
	for i in 3:
		for j in 2:
			_pastry(Vector3(-.12+.223*i,.935,-.185+.231*j),.34*i+.93*j)
	canvas.hide()
	add_child(canvas)
	canvas.add_child(prompt)
	prompt.set_anchors_preset(Control.PRESET_CENTER)
	prompt.offset_left=-160
	prompt.offset_right=160
	prompt.offset_top=65
	prompt.offset_bottom=106
	prompt.horizontal_alignment=HORIZONTAL_ALIGNMENT_CENTER
	prompt.grow_horizontal=Control.GROW_DIRECTION_BOTH
	prompt.mouse_filter=Control.MOUSE_FILTER_IGNORE
	prompt.custom_minimum_size.x=230
	prompt.add_theme_font_size_override("font_size",24)
	prompt.add_theme_constant_override("outline_size",6)

func ui(ru:String,tt:String)->String:
	return tt if tatar_ui else ru

func _action_hint(action):
	if action=="interact" and is_instance_valid(player) and gamepad==(player.get("CurrentInputDevice")=="gamepad"):
		var hint=player.get("InteractionHint")
		if hint: return hint
	for binding in InputMap.action_get_events(action):
		if not gamepad and binding is InputEventKey:
			var key=binding.physical_keycode if binding.physical_keycode else binding.keycode
			return "["+OS.get_keycode_string(key)+"]"
		if gamepad and binding is InputEventJoypadButton:
			var buttons=["A","B","X","Y","View","Guide","Menu","L3","R3","LB","RB","↑","↓","←","→"]
			var index=binding.button_index
			return "["+(buttons[index] if index>=0 and index<buttons.size() else str(index+1))+"]"
		if gamepad and binding is InputEventJoypadMotion: return "["+binding.as_text()+"]"
	return "[—]"

func action_pressed(event,action):
	# Held axes emit repeated motion events. Trigger the action only on the edge.
	if event is InputEventJoypadMotion: return Input.is_action_just_pressed_by_event(action,event,true)
	return (event is InputEventKey or event is InputEventJoypadButton) and event.is_action_pressed(action)

func _refresh_hud():
	# The language level is for conversations. Keep the interface verbs in
	# the UI language even when the player knows the original dish names.
	tatar_ui=TranslationServer.get_locale().get_slice("_",0)=="tt"
	tatar_dishes=tatar_ui or (is_instance_valid(player) and player.get("TatarLanguageLevel")=="fluent")
	interact_hint=_action_hint("interact")
	back_hint=_action_hint("ui_cancel" if gamepad else "carry_use")
	if back_hint==interact_hint: back_hint=_action_hint("carry_use")
	var source=player.get_node_or_null("Hud/InteractionPrompt") if is_instance_valid(player) else null
	if source:
		for label in [prompt,service.overlay]:
			label.add_theme_font_override("font",source.get_theme_font("font"))
			label.add_theme_font_size_override("font_size",source.get_theme_font_size("font_size"))
			label.add_theme_color_override("font_color",source.get_theme_color("font_color"))
		prompt.add_theme_color_override("font_outline_color",source.get_theme_color("font_outline_color"))
		prompt.add_theme_constant_override("outline_size",source.get_theme_constant("outline_size"))
	if service.ready_to_order: service.refresh()

func _controls_allowed(cam):
	if not cam or not is_visible_in_tree() or get_tree().paused or Input.mouse_mode!=Input.MOUSE_MODE_CAPTURED:
		return false
	if is_instance_valid(player):
		if player.get("ModalOpen") or player.get("VehicleControlled"): return false
		if service.occupied: return cam==service.view or cam==service.original
		return player.is_ancestor_of(cam)
	# Stand-alone F6 inspection uses the visitor in canteen.gd.
	return get_tree().current_scene==get_parent()

func _notification(what):
	if what==NOTIFICATION_PAUSED: _hide_hud()

func _hide_hud():
	canvas.hide()
	lid_drag=false
	pressing=false
	picked=false

func _crop(tex,offset,span):
	var m=StandardMaterial3D.new()
	m.albedo_texture=tex
	m.uv1_scale=Vector3(span.x,span.y,1)
	m.uv1_offset=Vector3(offset.x,offset.y,0)
	m.roughness=.76
	return m

func _pastry(p,a):
	var root=Node3D.new()
	add_child(root)
	pies.append(root)
	root.position=p
	root.rotation.y=a
	var t=SurfaceTool.new()
	t.begin(Mesh.PRIMITIVE_TRIANGLES)
	var rings=[[.086,0],[.103,.012],[.099,.028],[.084,.041],[.063,.052],[.036,.058],[.017,.06],[.014,.042]]
	var crust=mat(B,3,Vector2.ONE,.44)
	for side in 3:
		var u=Vector3.BACK.rotated(Vector3.UP,TAU*side/3.)
		var v=u.rotated(Vector3.UP,TAU/3.)
		for j in rings.size()-1:
			for n in 12:
				for k in [0,1,2,2,1,3]:
					var r=rings[j+(k>>1)]
					var f=(n+k%2)/12.
					var arch=sin(PI*f)
					var q=u.lerp(v,f)*r[0]*(1.+.29*arch)+Vector3.UP*r[1]*(1.+.095*arch)
					t.set_uv(Vector2(.5,.5)+Vector2(q.x,q.z)*4.3)
					t.add_vertex(q)
		for n in 10:
			var bead=obj(u*(.018+n*.0087)+Vector3.UP*(.061-.035*pow(n/9.,2.2)),Vector3(.015,.012,.019),crust,1,root)
			bead.rotation.y=side*TAU/3.+.54
		obj(u*.006+Vector3.UP*.05,Vector3(.012,.014,.015),mat(W,1),1,root)
	t.generate_normals()
	var shell=MeshInstance3D.new()
	shell.mesh=t.commit()
	shell.material_override=crust
	root.add_child(shell)

func _physics_process(dt):
	_hinge(minf(dt,.1))
	if not covers.is_empty(): _press_film()
	var cam=get_viewport().get_camera_3d()
	target=""
	prompt.text=""
	if not cam or not is_visible_in_tree():
		_hide_hud()
		return
	var eye=to_local(cam.global_position)
	if is_instance_valid(snow_source):
		var indoor=abs(eye.x)<5 and eye.z> -2.4 and eye.z<7.45 and eye.y>0 and eye.y<3.45
		if indoor: snow_source.layers=0
		elif snow_source.layers==0: snow_source.layers=snow_mask
	if eye.length()>13:
		_hide_hud()
		_restore_friction()
		grip=null
		hand=null
		return
	if not is_instance_valid(player) or not player.is_inside_tree():
		player=get_tree().get_first_node_in_group("player_controller")
	var enabled=_controls_allowed(cam)
	if enabled:
		var pad=is_instance_valid(player) and player.get("CurrentInputDevice")=="gamepad"
		if not canvas.visible or (not service.occupied and gamepad!=pad):
			gamepad=pad
			_refresh_hud()
		canvas.show()
	else:
		_hide_hud()
	_air(dt)
	_dry(dt)
	_touch(cam,minf(dt,1./30.))
	if not enabled or hand or grip: return
	if service.occupied: return
	if service.offer(cam):
		target="seat"
		prompt.text=interact_hint+" "+ui("Сесть за стол","Утыру")
		return
	focused_vent=_aim_vent(cam)
	if focused_vent:
		target="vent"
		prompt.text=interact_hint+" "+(ui("Закрыть форточку","Ябу") if focused_vent.open else ui("Открыть форточку","Ачу"))
		return
	aimed_pot=null
	var closest_cap=.19
	for pot in pots:
		var aim=pot.to_global(pot.cap.position)-cam.global_position
		var depth=aim.dot(-cam.global_basis.z)
		var miss=(aim+cam.global_basis.z*depth).length()
		if depth>0. and depth<1.85 and miss<closest_cap and not pot.busy:
			aimed_pot=pot
			closest_cap=miss
	if aimed_pot:
		target="stockpot"
		prompt.text=interact_hint+" "+(ui("Закрыть кастрюлю","Ябу") if aimed_pot.lifted else ui("Открыть кастрюлю","Ачу"))
		return
	if _aim_case(cam):
		target="lid"
		if transferring: return
		if not opened:
			prompt.text=interact_hint+" "+ui("Открыть витрину","Ачу")
		else:
			var close=back_hint+" "+ui("Закрыть витрину","Ябу")
			if chosen_pie:
				prompt.text=interact_hint+" "+ui("Взять эчпочмак на поднос","Өчпочмак алу")+"\n"+close
			elif not pies.is_empty() and not tatar_ui:
				prompt.text="Наведите прицел на эчпочмак\n"+close
			else: prompt.text=close
		return
	var d=radio.global_position-cam.global_position
	if d.length()<1.95 and d.normalized().dot(-cam.global_basis.z)>.89:
		target="radio"
		prompt.text=interact_hint+" "+(ui("Выключить радио","Радионы сүндерү") if radio.playing else ui("Включить радио","Радионы кабызу"))

func _aim_case(cam):
	chosen_pie=null
	var eye=to_local(cam.global_position)
	var ray=global_basis.inverse()*(-cam.global_basis.z)
	var center=lid.position+Vector3(0,-.116,.28)
	if eye.distance_to(center)>1.95: return false
	var local=eye-center
	var box=AABB(Vector3(-.39,-.15,-.31),Vector3(.78,.32,.62))
	var hit=box.intersects_ray(local,ray)!=null
	if opened and lid.rotation.x< -1.12 and not transferring:
		var best=1.96
		for pie in pies:
			var diff=pie.position+Vector3.UP*.032-eye
			var depth=diff.dot(ray)
			if depth<=0. or depth>=best: continue
			var miss=diff-ray*depth
			if Vector3(miss.x,miss.y*1.6,miss.z).length()<.09:
				chosen_pie=pie
				best=depth
	var handle=lid.to_global(Vector3(0,.049,.54))-cam.global_position
	return hit or handle.normalized().dot(-cam.global_basis.z)>.993

func _hinge(dt):
	if lid_drag and Input.mouse_mode!=Input.MOUSE_MODE_CAPTURED: lid_drag=false
	var goal=lid_goal if lid_drag else (1.42 if opened else 0.)
	var angle=-lid.rotation.x
	if angle==goal and lid_speed==0.: return
	var n=maxi(1,ceili(dt*120.))
	for i in n:
		var h=dt/n
		var drive=165. if lid_drag else 99.
		lid_speed+=h*((goal-angle)*drive-lid_speed*(20. if lid_drag else 14.))
		angle+=h*lid_speed
		if angle<0. or angle>1.45:
			angle=clampf(angle,0.,1.45)
			lid_speed*=-.12
		if abs(angle-goal)<.001 and abs(lid_speed)<.03:
			angle=goal
			lid_speed=0.
	lid.rotation.x=-angle

func _take_selected():
	if transferring or not opened or lid.rotation.x> -1.12 or not pies.has(chosen_pie): return
	var pie=chosen_pie
	chosen_pie=null
	pies.erase(pie)
	transferring=true
	var dest=tray_places.back()+Vector3((amount%3-1)*.153,.014,.077-.154*(amount>>1))
	var tween=create_tween().set_trans(Tween.TRANS_SINE)
	tween.tween_property(pie,"position",pie.position+Vector3(0,.385,.14),.3)
	tween.parallel().tween_property(pie,"scale",pie.scale*.79,.3)
	tween.tween_property(pie,"position",dest+Vector3.UP*.27,.64)
	tween.tween_property(pie,"position",dest,.23)
	tween.tween_callback(func(): transferring=false)
	amount+=1

func _input(e):
	if not canvas.visible or not _controls_allowed(get_viewport().get_camera_3d()): return
	# While seated the normal player input handler is suspended.
	if (service.occupied or target=="seat") and (e is InputEventKey or e is InputEventJoypadButton) and e.is_pressed() and not e.is_echo():
		var pad=e is InputEventJoypadButton
		if gamepad!=pad:
			gamepad=pad
			_refresh_hud()
	if service.occupied:
		if service.handle(e): get_viewport().set_input_as_handled()
		return
	if lid_drag and e is InputEventMouseMotion:
		lid_goal=clampf(lid_goal-e.relative.y*.008,0.,1.42)
		get_viewport().set_input_as_handled()
		return
	if e is InputEventMouseButton and e.button_index==MOUSE_BUTTON_LEFT and (lid_drag or (target=="lid" and not opened and not transferring and Input.mouse_mode==Input.MOUSE_MODE_CAPTURED)):
		lid_drag=e.pressed
		lid_goal=-lid.rotation.x
		pressing=false
		picked=false
		get_viewport().set_input_as_handled()
		return
	if e is InputEventMouseButton and e.button_index==MOUSE_BUTTON_LEFT:
		pressing=e.pressed and Input.mouse_mode==Input.MOUSE_MODE_CAPTURED
		picked=pressing
		if hand or grip: get_viewport().set_input_as_handled()
		return
	# Left mouse is also bound to interact, but here it owns the physical drag.
	if target=="": return
	if action_pressed(e,"interact"):
		if target=="seat":
			service.sit(get_viewport().get_camera_3d())
		elif target=="stockpot":
			aimed_pot.toggle()
		elif target=="vent" and focused_vent:
			focused_vent.open=not focused_vent.open
		elif target=="radio":
			if radio.playing: radio.stop()
			else: radio.play()
		elif target=="lid" and not lid_drag:
			if not opened: opened=true
			else: _take_selected()
	elif target=="lid" and opened and not transferring and (action_pressed(e,"carry_use") or (e is InputEventJoypadButton and e.is_action_pressed("ui_cancel"))):
		opened=false
	else: return
	get_viewport().set_input_as_handled()

func _surface(t,m,p):
	t.generate_normals()
	t.index()
	var node=MeshInstance3D.new()
	node.mesh=t.commit()
	node.material_override=m
	add_child(node)
	node.position=p
	return node

func _pad(pos,size,finish,k):
	var t=SurfaceTool.new()
	t.begin(Mesh.PRIMITIVE_TRIANGLES)
	var state={"tool":t,"pos":pos,"size":size,"finish":finish,"k":k,"face":0,"welt":0}
	while not _pad_advance(state): pass

func _pad_begin(pos,size,finish,k):
	var t=SurfaceTool.new()
	t.begin(Mesh.PRIMITIVE_TRIANGLES)
	return {"tool":t,"pos":pos,"size":size,"finish":finish,"k":k,"face":0,"welt":0}

func _pad_advance(state) -> bool:
	var t=state.tool
	var size=state.size
	var k=state.k
	if state.face<6:
		var face=state.face
		var axis=face%3
		var b=(axis+1)%3
		var c=(axis+2)%3
		var edge=size*.5-Vector3.ONE*.048
		var nx=176 if b==0 else 12
		var ny=176 if c==0 else 12
		for i in nx:
			for j in ny:
				for h in [0,2,1,1,2,3]:
					var uv=Vector2((i+h%2)/float(nx),(j+(h>>1))/float(ny))
					var q=Vector3.ZERO
					q[axis]=.5 if face<3 else -.5
					q[b]=(uv.x-.5)*(1 if face<3 else -1)
					q[c]=uv.y-.5
					q*=size
					var near=q.clamp(-edge,edge)
					q=near+.048*(q-near).normalized()
					var shade=1.
					var normal=(q-near).normalized()
					var st=Vector2(q.x,q.y if k else q.z)
					if k:
						var front=smoothstep(-.012,.063,-k*q.z)
						var crown=smoothstep(.285,.345,q.y)
						var seam=abs(sin((q.x+.82)*PI*11./1.64))
						var groove=pow(1.-seam,3.)
						var loft=.022*seam+.013*(1.-groove)
						var pressure=smoothstep(-.337,-.21,q.y)
						q+=normal*(loft-.012)*maxf(front,crown*.49)*pressure
						q.z+=k*(.105*q.y+.007*groove*front)
						shade=(1.-.59*groove*maxf(front,crown))*(.56+.44*pressure)
						st.y+=normal.y*.057
					else:
						var border=smoothstep(.21,.272,abs(q.z))
						q.y+=maxf(normal.y,0.)*(.012-.011*border)
						st.y+=normal.z*.047
						shade=1.-.53*smoothstep(.14,.26,abs(q.z))
					st.x+=normal.x*.058
					t.set_color(Color(shade,shade*.82,shade*.71))
					t.set_uv(Vector2(.5+st.x*.558,.5+st.y*1.19))
					t.add_vertex(q)
		state.face+=1
		return false
	if not k:
		_surface(t,state.finish,state.pos)
		return true
	var welt_end=min(state.welt+22,176)
	for i in range(state.welt,welt_end):
		for j in 8:
			for h in [0,2,1,1,2,3]:
				var u=(i+h%2)/176.
				var angle=TAU*(j+(h>>1))/8.
				var x=(u-.5)*1.544
				var seam=abs(sin((x+.82)*PI*11./1.64))
				var loft=.022*seam+.013*(1.-pow(1.-seam,3.))
				var y=.347+.49*(loft-.012)
				var point=Vector3(x,y,k*(.105*y-.019))
				t.set_color(Color(.62,.49,.42))
				t.set_uv(Vector2(.5+point.x*.558,.92+angle*.001))
				t.add_vertex(point+Vector3(0,cos(angle),sin(angle))*.005)
	state.welt=welt_end
	if state.welt<176: return false
	_surface(t,state.finish,state.pos)
	return true

const Tailor=preload("tailored.gd")
func _drape(rod,k,side,front=false):
	var height=2.018+.016*sin(rod.z)
	var cut=Tailor.build(k*side<0,height,rod.z)
	var fabric=MeshInstance3D.new()
	fabric.mesh=cut[0]
	add_child(fabric)
	fabric.position=rod-Vector3.UP*.039
	fabric.rotation.y=PI if front else -side*PI/2
	var motion=Fabric.new(fabric,cut[1],Tailor.WIDTH,height,.78)
	motion.outline=cut[2]
	hems.append(motion)
	if not front: vents.back().curtains.append(motion)
	for pin in cut[3]:
		var ring=MeshInstance3D.new()
		ring.mesh=TorusMesh.new()
		ring.mesh.inner_radius=.045
		ring.mesh.outer_radius=.055
		ring.mesh.rings=18
		ring.mesh.ring_segments=7
		ring.material_override=mat(W,3)
		add_child(ring)
		ring.position=rod+(Vector3(-pin.x,0,.039) if front else Vector3(side*.039,0,side*pin.x))
		if front: ring.rotation.z=PI/2
		else: ring.rotation.x=PI/2
		var delta=fabric.position+fabric.basis*pin-ring.position
		var hook=obj(ring.position+delta*.5,Vector3(.007,delta.length(),.007),mat(W,3),2)
		hook.quaternion=Quaternion(Vector3.UP,delta.normalized())

# Only direct stationary primitive children. Moving assemblies stay independent.
func _batch_fixed_props():
	var groups={}
	for node in get_children():
		if node is MeshInstance3D and node.mesh is PrimitiveMesh and node.material_override is ShaderMaterial:
			var key=[node.mesh.get_class(),node.material_override]
			if not groups.has(key): groups[key]=[]
			groups[key].append(node)
	for nodes in groups.values():
		if nodes.size()<3: continue
		var batch=MultiMeshInstance3D.new()
		batch.multimesh=MultiMesh.new()
		batch.multimesh.transform_format=MultiMesh.TRANSFORM_3D
		batch.multimesh.mesh=nodes[0].mesh
		batch.material_override=nodes[0].material_override
		batch.multimesh.instance_count=nodes.size()
		for i in nodes.size():
			batch.multimesh.set_instance_transform(i,nodes[i].transform)
			nodes[i].queue_free()
		add_child(batch)

func _lathe(p,profile,finish):
	var t=SurfaceTool.new()
	t.begin(Mesh.PRIMITIVE_TRIANGLES)
	for i in 64:
		for j in profile.size()-1:
			for h in [0,1,2,2,1,3]:
				var u=(i+h%2)/64.
				var a=profile[j+(h>>1)]
				var row=1.-(j+(h>>1))/float(profile.size()-1)
				if profile.size()==15: row=1.-a[1]*9.35 if j<8 else .06
				t.set_uv(Vector2(u,row))
				t.add_vertex(Vector3(cos(u*TAU)*a[0],a[1],sin(u*TAU)*a[0]))
	_surface(t,finish,p)

func _tea_service(p):
	var start=get_child_count()
	var ivory=_crop(TEA,Vector2(.025,.055),Vector2(.43,.095))
	ivory.roughness=.21
	ivory.cull_mode=BaseMaterial3D.CULL_DISABLED
	var gilt=mat(W,3,Vector2.ONE,.24)
	_lathe(p,[[0,0],[.045,0],[.052,.004],[.081,.012],[.086,.018],[.085,.021],[.079,.018],[.045,.007],[0,.007]],ivory)
	_lathe(p,[[.085,.019],[.085,.021]],gilt)
	var saucer=_dish(start,p+Vector3.UP*.004,.082,.008,.23,"Saucer")
	var pool=obj(Vector3.ZERO,Vector3.ONE,mat(TEA,1,Vector2.ONE,.13),2,saucer)
	pool.hide()
	saucer.move_child(pool,0)
	saucer.set_meta("reservoir",pool)
	saucer.set_meta("volume",0.)
	start=get_child_count()
	var porcelain=mat(TEA,0,Vector2(2,1),.23)
	_lathe(p,[[0,.007],[.03,.007],[.031,.012],[.034,.015],[.043,.025],[.049,.039],[.053,.057],[.054,.077],[.053,.086],[.051,.086],[.05,.076],[.049,.052],[.043,.031],[.032,.02],[0,.018]],porcelain)
	_lathe(p,[[.053,.084],[.0533,.0857],[.052,.0864]],gilt)
	var fluid=ShaderMaterial.new()
	fluid.shader=preload("tea_surface.gdshader")
	fluid.set_shader_parameter("porcelain",TEA)
	var liquid=MeshInstance3D.new()
	liquid.mesh=PlaneMesh.new()
	liquid.mesh.size=Vector2(.14,.14)
	liquid.material_override=fluid
	liquid.extra_cull_margin=.1
	liquid.cast_shadow=GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	add_child(liquid)
	liquid.position=p+Vector3.UP*.0465
	var t=SurfaceTool.new()
	t.begin(Mesh.PRIMITIVE_TRIANGLES)
	for i in 32:
		for j in 10:
			for h in [0,1,2,2,1,3]:
				var a=lerpf(-1.78,1.77,(i+h%2)/32.)
				var b=(j+(h>>1))*TAU/10.
				var q=Vector3(.051+cos(a)*(.025+.005*cos(b)),.052+sin(a)*(.021+.005*cos(b)),.005*sin(b))
				t.set_uv(Vector2(.5,.5))
				t.add_vertex(q.rotated(Vector3.UP,-1.34))
	_surface(t,ivory,p)
	var vapor=ShaderMaterial.new()
	vapor.shader=preload("tea_steam.gdshader")
	vapor.set_shader_parameter("steam",TEA)
	var plume=obj(p+Vector3.UP*.223,Vector3.ONE,vapor,3)
	plume.cast_shadow=GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	var cup=_dish(start,p+Vector3.UP*.0465,.044,.079,.32,"Tea")
	saucer.set_meta("supported",cup)
	cup.set_meta("saucer",saucer)
	var stream=obj(p,Vector3.ONE,mat(TEA,1,Vector2.ONE,.14),2)
	stream.hide()
	cup.set_meta("pourable",true)
	brews.append(preload("brew.gd").new(cup,liquid,plume,stream))

func _window_setting(side,z):
	var ice=ShaderMaterial.new()
	ice.shader=preload("winter_pane.gdshader")
	ice.set_shader_parameter("pane",LINEN)
	ice.set_shader_parameter("beads",preload("condensation.png"))
	var oak=mat(LINEN,3)
	for bay in [Vector2(-.905,.67),Vector2(0,1.14),Vector2(.905,.67)]:
		for span in [Vector2(1.605,1.47),Vector2(2.585,.49)]:
			var center=Vector3(side*5.055,span.x,z+bay.x)
			if bay.x==0 and span.x>2.:
				_transom(center,side,oak,ice)
				continue
			var pane_node=obj(center,Vector3(bay.y-.066,span.y-.066,1),ice,3)
			pane_node.rotation.y=-side*PI/2
			if span.x<2.:
				var coat=ice.duplicate()
				pane_node.material_override=coat
				coat.set_shader_parameter("size_m",Vector2(bay.y-.066,span.y-.066))
				windows.append(pane_node)
			pane_node.cast_shadow=GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
			for k in [-1,1]:
				obj(center+Vector3(-side*.076,k*(span.y*.5-.045),0),Vector3(.033,.023,bay.y-.068),oak)
				obj(center+Vector3(-side*.076,0,k*(bay.y*.5-.045)),Vector3(.033,span.y-.1,.023),oak)
	for dz in [-1.24,-.57,.57,1.24]:
		obj(Vector3(side*4.991,1.85,z+dz),Vector3(.066,2.02,.08),oak)
	for y in [.87,2.34,2.83]:
		obj(Vector3(side*4.99,y,z),Vector3(.073,.082,2.56),oak)
	var brass=mat(W,3,Vector2.ONE,.26)
	for k in [-1,1]:
		var catch=Vector3(side*4.943,1.51,z+k*.578)
		obj(catch,Vector3(.024,.112,.032),brass)
		obj(catch-Vector3.RIGHT*side*.043,Vector3(.019,.126,.019),brass,2)
		for dy in [-.043,.043]:
			obj(catch+Vector3(-side*.024,dy,0),Vector3(.057,.014,.014),brass)
		for y in [1.13,2.09]:
			obj(Vector3(side*4.939,y,z+k*1.22),Vector3(.026,.12,.026),brass,2)
	var p=Vector3(4.877*side,.898,z-side*.687)
	_lathe(p,[[0,0],[.105,0],[.114,.013],[.111,.02],[.071,.024],[.096,.178],[.105,.18],[.105,.205],[.09,.205],[.088,.18],[0,.18]],oak)
	for i in 15:
		var a=i*2.4
		var b=Vector3(.116*cos(a),.218+.018*(i%7),.135*sin(a))
		var stem=b-Vector3.UP*.142
		var st=obj(p+b-stem*.5,Vector3(.003,stem.length(),.003),mat(A,1),2)
		st.quaternion=Quaternion(Vector3.UP,stem.normalized())
		var leaf=SurfaceTool.new()
		leaf.begin(Mesh.PRIMITIVE_TRIANGLES)
		for j in 35:
			for n in [0,1,2]:
				var phi=TAU*(j+n-1)/35.
				var span=0. if n==0 else .058+.006*cos(7.*phi)+.002*cos(14.*phi)
				var u=cos(phi)*span
				var v=sin(phi)*span
				leaf.set_uv(Vector2(.5+u*7.,.5+v*7.))
				leaf.add_vertex(b+Vector3(u,.25*span+.006*sin(7.*phi)*span/.06,v).rotated(Vector3.RIGHT,.52+.28*sin(a)).rotated(Vector3.UP,a))
		_surface(leaf,mat(TEA,3),p)

const FLOWERS=preload("tulips.png")

func _pitcher(base,side):
	var glaze=_crop(FLOWERS,Vector2(.009,.009),Vector2(.48,.48))
	glaze.cull_mode=BaseMaterial3D.CULL_DISABLED
	glaze.roughness=.24
	glaze.albedo_color=Color("d4cfc3")
	var line=_crop(FLOWERS,Vector2(.516,.52),Vector2(.46,.45))
	line.metallic=.76
	line.roughness=.27
	var shape=[[0,0],[.053,0],[.06,.004],[.061,.012],[.07,.024],[.072,.048],[.068,.078],[.059,.126],[.053,.168],[.054,.191],[.06,.204],[.061,.209],[.056,.209],[.053,.204],[.048,.183],[.048,.155],[.061,.08],[.063,.03],[0,.016]]
	var t=SurfaceTool.new()
	t.begin(Mesh.PRIMITIVE_TRIANGLES)
	for i in 80:
		for j in shape.size()-1:
			for h in [0,1,2,2,1,3]:
				var angle=(i+h%2)*TAU/80.
				var a=shape[j+(h>>1)]
				var u=.5+.324*atan2(sin(angle),abs(cos(angle)))
				t.set_uv(Vector2(clampf(u,.005,.995),clampf(1.-a[1]/.201,.005,.995) if j<12 else .01))
				t.add_vertex(Vector3(cos(angle)*a[0],a[1],sin(angle)*a[0]))
	for i in 32:
		for j in 12:
			for h in [0,1,2,2,1,3]:
				var a=lerpf(-1.88,1.88,(i+h%2)/32.)
				var b=(j+(h>>1))*TAU/12.
				t.set_uv(Vector2(.024+.02*sin(b),.48+.38*sin(a)))
				t.add_vertex(Vector3(.009*sin(b),.125+(.064+.008*cos(b))*sin(a),side*(.064+(.043+.008*cos(b))*cos(a))))
	_surface(t,glaze,base)
	_lathe(base,[[.061,.206],[.0615,.2095],[.0555,.2095]],line)
	_lathe(base,[[.0613,.009],[.0613,.012]],line)

func _bouquet(vase):
	var petals=SurfaceTool.new()
	petals.begin(Mesh.PRIMITIVE_TRIANGLES)
	var foliage=_crop(FLOWERS,Vector2(.014,.514),Vector2(.47,.47))
	foliage.cull_mode=BaseMaterial3D.CULL_DISABLED
	foliage.backlight_enabled=true
	foliage.backlight=Color(.12,.18,.035)
	var blades=SurfaceTool.new()
	blades.begin(Mesh.PRIMITIVE_TRIANGLES)
	for i in [-1,0,1]:
		var root=vase+Vector3(0,.18,.012*i)
		var end=vase+Vector3(.042*sin(4*i),.411-.046*abs(i)-i*.016,i*.113)
		var axis=(end-root).normalized()
		var stalk=obj((root+end)*.5,Vector3(.007,root.distance_to(end),.007),foliage,2)
		stalk.quaternion=Quaternion(Vector3.UP,axis)
		for j in [-1,1]:
			var azimuth=i*1.76+j*1.47
			var out=Vector3(cos(azimuth),0,sin(azimuth))
			var lateral=out.cross(Vector3.UP)
			for row in 14:
				for col in 6:
					for h in [0,1,2,2,1,3]:
						var u=(col+h%2)/6.
						var v=(row+(h>>1))/14.
						var mid=root.lerp(end,.29+.57*v)
						var breadth=.021*pow(sin(v*PI),.69)
						var curl=.077*v*v+.006*abs(u*2.-1.)
						blades.set_uv(Vector2(u,1.-v))
						blades.add_vertex(mid+out*curl+lateral*(u*2.-1.)*breadth-Vector3.UP*.045*v*v*v)
		for leaf in 6:
			var heading=leaf*TAU/6.+i
			for r in 9:
				for col in 6:
					for idx in [0,1,2,2,1,3]:
						var u=(col+idx%2)/6.
						var v=(r+(idx>>1))/9.
						var angle=heading+(u-.5)*1.95
						var radius=.005+.022*sin(PI*v*.77)+.004*(leaf%2)+.007*v*v
						var point=Vector3(sin(angle)*radius,v*(.084-.023*pow(abs(u-.5)*2.,2.)+.006*sin(leaf)),cos(angle)*radius)
						petals.set_uv(Vector2(.04+u*.89,.96-v*.91))
						petals.add_vertex(end+Quaternion(Vector3.UP,axis)*point)
	_surface(blades,foliage,Vector3.ZERO)
	var bloom=_crop(FLOWERS,Vector2(.513,.009),Vector2(.474,.478))
	bloom.backlight_enabled=true
	bloom.backlight=Color(.19,.012,.004)
	bloom.albedo_color=Color("cfad94")
	bloom.roughness=.86
	bloom.cull_mode=BaseMaterial3D.CULL_DISABLED
	_surface(petals,bloom,Vector3.ZERO)

func _hanging_edge(anchor,w):
	var t=SurfaceTool.new()
	t.begin(Mesh.PRIMITIVE_TRIANGLES)
	for i in 24:
		for j in 8:
			for h in [0,1,2,2,1,3]:
				var u=(i+h%2)/24.
				var v=(j+(h>>1))/8.
				t.set_uv(Vector2(u,v))
				t.set_uv2(Vector2(u,v))
				t.add_vertex(Vector3((u-.5)*(w+.014),-.212*v,.006+v*.004*sin(26.*u)*sin(PI*u)))
	var panel=_surface(t,null,Vector3.ZERO)
	panel.reparent(anchor,false)
	var cloth=Fabric.new(panel,LINEN,w,.212)
	var vinyl=MeshInstance3D.new()
	vinyl.mesh=panel.mesh
	vinyl.extra_cull_margin=.14
	vinyl.cast_shadow=GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	anchor.add_child(vinyl)
	cloth.overlay=ShaderMaterial.new()
	cloth.overlay.shader=preload("hanging_pvc.gdshader")
	cloth.overlay.set_shader_parameter("width",w)
	cloth.overlay.set_shader_parameter("relief",preload("pvc_height.png"))
	cloth.overlay.set_shader_parameter("displacement",cloth.film)
	vinyl.material_override=cloth.overlay
	hems.append(cloth)

func _dish(start,center,r,h,mass_kg,title):
	var body=RigidBody3D.new()
	body.name=title
	body.mass=mass_kg
	body.collision_layer=DISH_LAYER
	body.collision_mask=1|DISH_LAYER
	body.continuous_cd=true
	body.position=center
	body.angular_damp=2.2
	body.linear_damp=1.6
	body.physics_material_override=PhysicsMaterial.new()
	body.physics_material_override.friction=.58
	var end=get_child_count()
	add_child(body)
	var parts=[]
	for i in range(start,end): parts.append(get_child(i))
	for part in parts: part.reparent(body,true)
	var col=CollisionShape3D.new()
	col.shape=CylinderShape3D.new()
	col.shape.radius=r
	col.shape.height=h
	col.shape.margin=.001
	# Keep the initial place setting exact until picked up. Thin stacked bodies
	# otherwise resolve their contact margins while the world is loading.
	body.freeze=true
	# Compensate for resting contact penetration on the tabletop.
	col.position.y=-.011
	col.name="DishShape"
	body.add_child(col)
	dishes.append(body)
	return body

func _touch(cam,dt):
	var eye=cam.global_position
	var ray=-cam.global_basis.z
	if not pressing or picked:
		wiping=null
		hand=null
		grip=null
	var moved=eye.distance_to(previous_eye)
	previous_eye=eye
	var closest=1.72
	var contact
	if picked:
		var query=PhysicsRayQueryParameters3D.create(eye,eye+ray*closest,1|DISH_LAYER)
		var hit=get_world_3d().direct_space_state.intersect_ray(query)
		if hit:
			closest=eye.distance_to(hit.position)
			if hit.collider in dishes:
				hand=hit.collider
				_wake_dish(hand)
				if hand.has_meta("supported"):
					var supported=hand.get_meta("supported")
					if supported.freeze: _wake_dish(supported)
				reach=clampf(closest*.74,.39,.79)
	var moving=[]
	for body in dishes:
		if not body.freeze and not body.sleeping: moving.append(body)
	for h in hems:
		if picked and not hand:
			var dist=h.hit(eye,ray)
			if dist<closest:
				contact=h
				closest=dist
		if moved>.0003 and moved<.25:
			var q=h.node.to_local(eye)
			if abs(q.x)<h.width*.5+.12 and abs(q.z)<.31 and q.y> -h.height and q.y<1.37:
				q.y=clampf(q.y,-h.height,-.15)
				h.push(q,clampf(moved*12.,0.,.42)*(-1 if q.z>0 else 1))
		for body in moving:
			var q=h.node.to_local(body.global_position)
			if abs(q.z)<.066 and abs(q.x)<h.width*.5 and q.y<0 and q.y> -h.height:
				h.push(q,body.linear_velocity.dot(h.node.global_basis.z)*.36)
		_advance_edge(h,dt)
	if not settling.is_empty(): _settle_dishes(dt)
	if not hand and not grip and canvas.visible and not service.occupied:
		var glass_hit=_glass_at(eye,ray,closest)
		if glass_hit:
			prompt.text=ui("Зажмите ЛКМ и протрите стекло","LMB · Сөртү")
			if picked:
				wiping=glass_hit[0]
				last_mark=glass_hit[1]
				contact=null
			if pressing and wiping==glass_hit[0]:
				_wipe(wiping,glass_hit[1],picked)
		else: wiping=null
	if contact:
		grip_point=contact.node.to_local(eye+ray*closest)
		if contact.overlay:
			grip=contact
		else:
			contact.push(grip_point,-1.6)
	if grip:
		var pull=grip.node.to_local(eye+ray*.45)
		if pull.distance_to(grip_point)>1.52:
			grip=null
		else:
			grip.tug(grip_point,clampf(pull.z*.3+.028,.012,.108))
			prompt.text=ui("Отпустите ЛКМ","LMB · Җибәрү")
	picked=false
	if hand:
		prompt.text=ui("Отпустите ЛКМ","LMB · Җибәрү")
		var delta=eye+ray*reach+Vector3.UP*.085-hand.global_position
		if delta.length()>1.4:
			hand=null
		else:
			hand.sleeping=false
			hand.apply_central_force(hand.mass*((delta*126.-hand.linear_velocity*20.).limit_length(32.)+Vector3.UP*9.8))
			var upright=Vector3.UP
			if hand.has_meta("pourable"):
				prompt.text=ui("Отпустите ЛКМ   ·   ПКМ наклонить","LMB · Җибәрү     RMB · Аудару")
				if Input.is_mouse_button_pressed(MOUSE_BUTTON_RIGHT):
					upright=(Vector3.UP*.43+cam.global_basis.x).normalized()
			hand.angular_velocity=hand.global_basis.y.cross(upright)*9.
	for arrangement in arrangements:
		var pitcher=arrangement[0]
		var joint=arrangement[1]
		var inertia=pitcher.global_basis.inverse()*(pitcher.linear_velocity-arrangement[2])
		arrangement[2]=pitcher.linear_velocity
		var impulse=Vector3(-inertia.z,0,inertia.x).limit_length(.8)
		var rate=arrangement[3]+impulse*2.7
		rate-=(joint.rotation*92.+rate*6.)*dt
		joint.rotation=(joint.rotation+rate*dt).limit_length(.115)
		arrangement[3]=rate
	for brew in brews:
		brew.step(dt,self)
		var dish=brew.cup.get_meta("saucer")
		if dish.global_basis.y.y<.92 and dish.get_meta("volume")>0.:
			_pour(dish.to_global(Vector3(0,.01,0)),dish.get_meta("volume"),brew.stream)
			dish.set_meta("volume",0.)
			dish.get_meta("reservoir").hide()

func _settle_dishes(dt):
	for body in settling.keys():
		if body==hand or body.freeze:
			settling.erase(body)
			continue
		if body in sliding or Vector2(body.linear_velocity.x,body.linear_velocity.z).length()>.085 or abs(body.linear_velocity.y)>.25 or body.global_basis.y.y<.98:
			settling[body]=0.
			continue
		settling[body]+=dt
		if settling[body]>.32:
			body.linear_velocity=Vector3.ZERO
			body.angular_velocity=Vector3.ZERO
			body.freeze=true
			if body.has_meta("supported"):
				var cup=body.get_meta("supported")
				if cup!=hand and cup in settling and cup.position.distance_to(body.position)<.075 and cup.global_basis.y.y>.98:
					cup.linear_velocity=Vector3.ZERO
					cup.angular_velocity=Vector3.ZERO
					cup.freeze=true
					settling.erase(cup)
			settling.erase(body)

func _restore_friction():
	for body in sliding:
		body.physics_material_override.friction=sliding[body]
	sliding.clear()

func _advance_edge(h,dt):
	if not sliding.is_empty() and (h==grip or grip==null): _restore_friction()
	if not h.overlay or h!=grip:
		h.step(dt)
		return
	var col=clampi(roundi((grip_point.x/h.width+.5)*8.),1,7)
	var row=clampi(roundi(-grip_point.y/h.height*6.),1,6)
	var index=row*9+col
	var before=h.film[index]
	h.step(dt)
	var speed=(h.film[index]-before)/dt
	if speed<.035: return
	var outward=h.node.global_basis.z.normalized()
	for body in dishes:
		if body==hand: continue
		if body.has_meta("saucer"):
			var relative=body.position-body.get_meta("saucer").position
			if relative.y>.025 and Vector2(relative.x,relative.z).length()<.076: continue
		var q=h.node.to_local(body.global_position)
		if q.z>0 or q.z<-.83 or abs(q.x)>h.width*.5: continue
		var collider=body.get_node("DishShape")
		var bottom=q.y+collider.position.y-collider.shape.height*.5
		if abs(bottom)>.014: continue
		var distance=Vector2(q.x-grip_point.x,q.z).length()
		var coupling=1.-smoothstep(.085,.72,distance)
		var slip=speed*coupling-body.linear_velocity.dot(outward)
		if coupling<.04 or slip<.025: continue
		var mass_on_sheet=body.mass
		if body.has_meta("supported"):
			var cup=body.get_meta("supported")
			if cup.freeze:
				mass_on_sheet+=cup.mass
				_wake_dish(cup)
				settling[cup]=0.
		_wake_dish(body)
		body.sleeping=false
		var traction=body.physics_material_override.friction*9.81*mass_on_sheet
		# The static tabletop would otherwise cancel the moving sheet's friction.
		settling[body]=0.
		sliding[body]=body.physics_material_override.friction
		body.physics_material_override.friction=.08
		var impulse=minf(slip*body.mass,minf(traction,3.8*coupling)*dt)
		body.apply_central_impulse(outward*impulse)

func _wake_dish(body):
	if not body.freeze: return
	body.freeze=false
	body.sleeping=false

func _transom(center,side,oak,ice):
	var sash=AnimatableBody3D.new()
	sash.sync_to_physics=false
	add_child(sash)
	sash.position=center+Vector3(-side*.044,.199,0)
	var shape=CollisionShape3D.new()
	shape.shape=BoxShape3D.new()
	shape.shape.size=Vector3(.056,.402,1.052)
	shape.position.y=-.201
	sash.add_child(shape)
	var pane_node=obj(Vector3(0,-.201,0),Vector3(1.002,.354,1),ice,3,sash)
	pane_node.rotation.y=-side*PI/2
	pane_node.cast_shadow=GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	var metal=mat(W,3,Vector2.ONE,.28)
	for k in [-1,1]:
		obj(Vector3(0,-.201+k*.18,0),Vector3(.06,.046,1.054),oak,0,sash)
		obj(Vector3(0,-.201,.504*k),Vector3(.06,.323,.044),oak,0,sash)
		obj(Vector3(side*.032,0,k*.361),Vector3(.021,.098,.021),metal,2,sash).rotation.x=PI/2
		obj(Vector3(-side*.048,-.38,k*.055),Vector3(.045,.012,.014),metal,0,sash)
	obj(Vector3(-side*.07,-.38,0),Vector3(.016,.131,.016),metal,2,sash).rotation.x=PI/2
	var outside=AudioStreamPlayer3D.new()
	add_child(outside)
	outside.position=center
	outside.unit_size=2.
	outside.max_distance=9.
	vents.append({"audio":outside,"delay":.22,"body":sash,"side":side,"open":false,"flow":0.,"curtains":[]})

func _aim_vent(cam):
	var eye=to_local(cam.global_position)
	for vent in vents:
		var delta=vent.body.position-Vector3.UP*.28-eye
		if eye.x*vent.side>4.99 or delta.length()>3.38: continue
		var axis=global_basis.inverse()*(-cam.global_basis.z)
		if abs(axis.x)<.001 or delta.x*axis.x<=0: continue
		var hit=axis*(delta.x/axis.x)-delta
		if abs(hit.z)<.55 and abs(hit.y)<.275: return vent
	return null

func _air(dt):
	breeze_clock+=dt
	street_delay-=dt
	for vent in vents:
		var sash=vent.body
		var angle=vent.side*.87 if vent.open else 0.
		sash.rotation.z=move_toward(sash.rotation.z,angle,dt*1.52)
		vent.flow=lerpf(vent.flow,absf(sin(sash.rotation.z)),1.-exp(-dt*3.))
		var source=vent.audio
		if vent.flow<.001:
			if source.playing: source.stop()
			vent.flow=0.
			continue
		source.volume_db=linear_to_db(.23*vent.flow)
		vent.delay-=dt
		if vent.open and vent.delay<=0. and not source.playing:
			var cue=0
			if street_delay<=0.:
				cue=randi_range(1,2)
				street_delay=randf_range(24.,47.)
			source.stream=OUTSIDE[cue]
			source.pitch_scale=randf_range(.92,1.05)
			source.play()
			vent.delay=randf_range(6.6,10.4)
		var gust=vent.flow*(1.+.29*sin(breeze_clock*3.4+sash.position.z))
		for curtain in vent.curtains:
			var bound=curtain.bounds(-.87)
			var u=.78 if curtain.node.position.z<sash.position.z else .22
			curtain.push(Vector3(lerpf(bound.x,bound.y,u),-.87,0),dt*gust*8.)
	for brew in brews:
		var wind=Vector3.ZERO
		for vent in vents:
			var offset=brew.cup.position-vent.body.position
			var distance=Vector2(offset.x*.42,offset.z).length()
			wind.x-=vent.side*vent.flow*(1.-smoothstep(.3,1.74,distance))
		brew.steam.material_override.set_shader_parameter("draft",global_basis*wind)

func _glass_at(eye,ray,limit):
	if abs(to_local(eye).x)<3.3: return []
	for glass in windows:
		var origin=glass.to_local(eye)
		var direction=glass.global_basis.inverse()*ray
		if origin.z<=0. or direction.z>=-.001: continue
		var distance=-origin.z/direction.z
		if distance>=limit: continue
		var q=origin+direction*distance
		if abs(q.x)>.47 or abs(q.y)>.48: continue
		for h in hems:
			if h.tie>0. and h.hit(eye,ray)<distance: return []
		return [glass,Vector2(q.x*glass.scale.x,-q.y*glass.scale.y)]
	return []

func _wipe(glass,point,first):
	if not first and point.distance_to(last_mark)<.014: return
	var paint=glass.material_override
	if not glass.has_meta("marks"):
		glass.set_meta("marks",[])
		drying.append(glass)
	var marks=glass.get_meta("marks")
	if marks.size()>=32: marks.pop_front()
	if point.distance_to(last_mark)>.22: last_mark=point
	marks.append([Vector4(last_mark.x,last_mark.y,point.x,point.y),breeze_clock])
	last_mark=point
	var strokes=PackedVector4Array()
	var times=PackedFloat32Array()
	strokes.resize(32)
	times.resize(32)
	for i in marks.size():
		strokes[i]=marks[i][0]
		times[i]=marks[i][1]
	paint.set_shader_parameter("strokes",strokes)
	paint.set_shader_parameter("times",times)
	paint.set_shader_parameter("now",breeze_clock)
	paint.set_shader_parameter("count",marks.size())

func _dry(_dt):
	for i in range(drying.size()-1,-1,-1):
		var glass=drying[i]
		var paint=glass.material_override
		if breeze_clock-glass.get_meta("marks").back()[1]>18.:
			paint.set_shader_parameter("count",0)
			glass.remove_meta("marks")
			drying.remove_at(i)
		else: paint.set_shader_parameter("now",breeze_clock)
