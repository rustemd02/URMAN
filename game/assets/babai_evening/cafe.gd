extends Node3D
const B=preload("booth.png")
const F=preload("family.png")
const T=preload("trays.png")
const A=preload("brick.png")
const M=preload("enamel.png")
const W=preload("civic.png")
var materials={}
var hems=[]
var radio=AudioStreamPlayer3D.new()
var lid=Node3D.new()
var pies=[]
var target=""
var prompt=Label.new()
var opened=false
var amount=0
var speeds=[]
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

func _ready():
	var steel=mat(M,3,Vector2.ONE,.26)
	var wood=mat(W,1)
	var green=mat(A,1)
	var red=mat(B,2,Vector2.ONE,.28)
	var cushion=mat(B,1,Vector2.ONE,.53)
	var china=mat(M,0)
	var glass=pane()
	for side in [-1,1]:
		var x=side*3.04
		for z in [2.25,5.34]:
			var p=Vector3(x,.79,z)
			obj(p,Vector3(1.55,.012,.89),mat(B,0,Vector2(1.6,.92)))
			obj(p+Vector3.UP*.008,Vector3(1.553,.003,.893),glass)
			for k in [-1,1]:
				for axis in [0,1]:
					var anchor=Node3D.new()
					add_child(anchor)
					anchor.position=p+Vector3(.774*k,0,0) if axis==0 else p+Vector3(0,0,.444*k)
					anchor.rotation.y=k*PI/2 if axis==0 else (0 if k>0 else PI)
					var flap=Node3D.new()
					anchor.add_child(flap)
					obj(Vector3(0,-.106,0),Vector3(.89 if axis==0 else 1.55,.212,.008),mat(B,0,Vector2(.92 if axis==0 else 1.6,.22)))
					var hem=get_child(-1)
					hem.reparent(flap,false)
					hems.append(flap)
					speeds.append(0.)
				if side<0:
					obj(p+Vector3(0,-.56,k*.76),Vector3(1.62,.39,.51),wood)
					_pad(p+Vector3(0,-.346,k*.75),Vector3(1.64,.144,.55),cushion,0)
					_pad(p+Vector3(0,.019,k*.96),Vector3(1.64,.694,.165),cushion,k)
					obj(p+Vector3(0,.362,k*.98),Vector3(.013,1.51,.013),china,2).rotation.z=PI/2
				for f in [-1,1]:
					var decal=_crop(preload("labels.png"),Vector2(.32 if k<0 else .265,.018 if k<0 else .143),Vector2(.36 if k<0 else .47,.091))
					obj(p+Vector3(.063*k,.07,.041*f),Vector3(.07,.026,1),decal,3).rotation.y=PI if f<0 else 0
			var vase=p+Vector3(side*.48,.008,0)
			obj(vase+Vector3.UP*.077,Vector3(.129,.156,.129),china,1)
			obj(vase+Vector3.UP*.143,Vector3(.089,.065,.089),china,2)
			for i in [-1,0,1]:
				obj(vase+Vector3(i*.047,.221,0),Vector3(.008,.26,.008),green,2).rotation.z=-i*.42
				obj(vase+Vector3(i*.059,.235,.015),Vector3(.038,.138,.016),green,1).rotation.z=.56-i*.44
				for j in 4:
					obj(vase+Vector3(i*.099+.014*cos(j*PI/2),.36-.04*abs(i),.014*sin(j*PI/2)),Vector3(.041,.084,.042),red,1).rotation.z=-i*.35
			var slip=StandardMaterial3D.new()
			slip.albedo_texture=preload("breakfast.png")
			slip.roughness=.96
			var sign=p+Vector3(-side*.48,.16,0)
			obj(sign-Vector3.UP*.136,Vector3(.08,.03,.225),wood)
			for k in [-1,1]:
				var card=obj(sign+Vector3(.013*k,0,0),Vector3(.194,.291,1),slip,3)
				card.rotation.y=k*PI/2
				card.rotate_object_local(Vector3.RIGHT,-.087)
			for j in 8:
				obj(p+Vector3(0,.127,.146+j*.004),Vector3(.147,.126,.002),mat(W,2)).rotation.z=.035*(j-4)
			var lamp=p+Vector3.UP*1.53
			obj(lamp+Vector3.UP*.57,Vector3(.012,1.14,.012),wood,2)
			obj(lamp,Vector3(.54,.257,.54),red,1)
			obj(lamp-Vector3.UP*.063,Vector3(.524,.062,.524),china,2)
			obj(lamp-Vector3.UP*.084,Vector3(.249,.149,.249),get_parent().bulb,1)
			for k in [-1,1]:
				var rod=Vector3(side*4.77,2.95,z+1.01*k)
				_drape(rod,k,side)
			obj(Vector3(4.76*side,2.92,z),Vector3(2.58,.21,.073),mat(B,0,Vector2(2.6,.22))).rotation.y=PI/2
		_front(side)
	for i in 2:
		var photo=Vector3(-1.41-i*.65,1.83,7.36)
		obj(photo,Vector3(.6,.6,.049),wood)
		obj(photo-Vector3.BACK*.029,Vector3(.535,.535,1),mat(F,i),3).rotation.y=PI
	_counter()
	_batch_fixed_props()
	if get_parent().get_parent()!=get_tree().root:
		snow_source=get_parent().get_parent().get_parent().find_child("AgentBSnow",true,false)
		if snow_source: snow_mask=snow_source.layers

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
		obj(Vector3(x+k*.976,1.87,7.34),Vector3(.065,1.94,.39),mat(B,0,Vector2(.39,2))).rotation.y=PI/2

func _counter():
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
		var sample=Vector3(3.47,.814,2.25 if k<2 else 5.34)
		sample.z+=.205 if k%2 else -.205
		sample.x-=.4 if k%2 else .32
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
	var canvas=CanvasLayer.new()
	add_child(canvas)
	canvas.add_child(prompt)
	prompt.set_anchors_preset(Control.PRESET_CENTER)
	prompt.position+=Vector2(-115,65)
	prompt.horizontal_alignment=HORIZONTAL_ALIGNMENT_CENTER
	prompt.custom_minimum_size.x=230
	prompt.add_theme_constant_override("outline_size",6)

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
	var cam=get_viewport().get_camera_3d()
	if not cam or not is_visible_in_tree(): return
	var eye=to_local(cam.global_position)
	target=""
	prompt.text=""
	if is_instance_valid(snow_source):
		var indoor=abs(eye.x)<5 and eye.z> -2.4 and eye.z<7.45 and eye.y>0 and eye.y<3.45
		if indoor: snow_source.layers=0
		elif snow_source.layers==0: snow_source.layers=snow_mask
	if eye.length()>13: return
	for i in hems.size():
		var h=hems[i]
		var pt=h.get_parent().to_local(cam.global_position)
		var contact=abs(pt.x)<(.48 if i%2==0 else .8) and abs(pt.z)<.34 and pt.y>0 and pt.y<1.38
		var goal=clampf((.34-pt.z)*-3.,-.75,0.) if contact else 0.
		speeds[i]+=(80.*(goal-h.rotation.x)-9.*speeds[i])*dt
		h.rotation.x+=speeds[i]*dt
	if Input.mouse_mode!=Input.MOUSE_MODE_CAPTURED: return
	for key in ["lid","radio"]:
		var pos=lid.position+Vector3(0,0,.4) if key=="lid" else radio.position
		var d=to_global(pos)-cam.global_position
		if d.length()<1.95 and d.normalized().dot(-cam.global_basis.z)>.89:
			target=key
			if key=="radio":
				prompt.text="E · Радионы сүндерү" if radio.playing else "E · Радионы кабызу"
			else:
				prompt.text="E · Ачу" if not opened else ("E · Өчпочмак алу   F · Ябу" if pies.size() else "F · Ябу")

func _input(e):
	if target=="" or not e is InputEventKey or not e.pressed or e.echo or Input.mouse_mode!=Input.MOUSE_MODE_CAPTURED: return
	if e.physical_keycode==KEY_E:
		if target=="radio":
			if radio.playing: radio.stop()
			else: radio.play()
		elif not opened:
			opened=true
			create_tween().tween_property(lid,"rotation:x",-1.19,.42).set_trans(Tween.TRANS_SINE)
		elif pies.size() and lid.rotation.x<-.95:
			var pie=pies.pop_back()
			var dest=tray_places.back()+Vector3((amount%3-1)*.153,.014,.077-.154*(amount>>1))
			pie.scale*=.79
			var tween=create_tween()
			tween.tween_property(pie,"position",pie.position+Vector3.UP*.38,.21)
			tween.tween_property(pie,"position",dest+Vector3.UP*.27,.42)
			tween.tween_property(pie,"position",dest,.2)
			amount+=1
	elif e.physical_keycode==KEY_F and target=="lid" and opened:
		opened=false
		create_tween().tween_property(lid,"rotation:x",0.,.39)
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

func _pad(pos,size,finish,k):
	var t=SurfaceTool.new()
	t.begin(Mesh.PRIMITIVE_TRIANGLES)
	for face in 6:
		var axis=face%3
		var b=(axis+1)%3
		var c=(axis+2)%3
		var edge=size*.5-Vector3.ONE*.048
		var nx=144 if b==0 else 12
		var ny=144 if c==0 else 12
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
					if k:
						var seam=abs(sin((q.x+.82)*PI*11./1.64))
						q.z+=k*(.075*q.y+.021*pow(1.-seam,2.)*smoothstep(.0,.04,-k*q.z))
					t.set_uv(Vector2(q.x,q.y if k else q.z)*1.25)
					t.add_vertex(q)
	_surface(t,finish,pos)

func _drape(rod,k,side):
	var t=SurfaceTool.new()
	t.begin(Mesh.PRIMITIVE_TRIANGLES)
	for i in 52:
		for j in 18:
			for h in [0,1,2,2,1,3]:
				var u=(i+h%2)/52.
				var v=(j+(h>>1))/18.
				var tie=exp(-19.*pow(v-.645,2.))
				var fold=sin(u*32.+v*.84)*.035+sin(u*16.-v)*.011
				t.set_uv(Vector2(u,v))
				t.add_vertex(Vector3(fold*(1.-tie*.55),-v*(2.+fold*.45),k*((u-.5)*(.76-.54*tie)+.14*tie-.08)))
	_surface(t,mat(B,0,Vector2(.73,1.92)),rod)
	obj(rod+Vector3(0,-1.29,.06*k),Vector3(.13,.05,.255),mat(A,1))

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
