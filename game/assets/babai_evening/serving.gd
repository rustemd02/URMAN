extends Node3D
# All countertop heights in metres relative to the tiled floor.
const STEEL="9ca6a4"
const INK="18373a"
const IVORY="fff0c9"
const RED="913529"
const MENU=[["Токмачлы аш","300 г",95],["Татарча азу","250 г",185],["Өчпочмак","100 г",65],["Чәк-чәк","70 г",55],["Сөтле чәй","200 мл",30]]
const ATLAS=preload("food.png")
var mats={}
var portions=[]
var bits={}
func _ready():
	name="LunchService"
	for i in 4:
		var m=StandardMaterial3D.new()
		m.albedo_texture=ATLAS
		m.uv1_scale=Vector3(.472,.472,1)
		m.uv1_offset=Vector3(.014+.5*(i%2),.014+.5*(i>>1),0)
		m.roughness=.54 if i==2 else .26
		m.cull_mode=BaseMaterial3D.CULL_DISABLED
		portions.append(m)
	_board()
	for i in 3:
		_pot(Vector3(-2.04+.72*i,.92,-.10),[.245,.221,.191][i],[.35,.29,.26][i],["e1e9ce","a1d6ce","e7bc6d"][i],i)
	_trays()
	_tea()
	_flush()

func _mat(c):
	if not mats.has(c):
		var m=StandardMaterial3D.new()
		m.albedo_color=Color(c)
		m.roughness=.94 if c==INK else (.28 if c!=IVORY else .41)
		m.metallic_specular=0. if c==INK else .36
		m.metallic=.63 if c==STEEL else .06
		m.cull_mode=BaseMaterial3D.CULL_DISABLED
		var tile=["e1e9ce","a1d6ce","e7bc6d",STEEL,IVORY].find(c)
		if tile>=0:
			tile=tile%4
			m.albedo_color=Color.WHITE
			m.albedo_texture=preload("enamel.png")
			m.uv1_scale=Vector3(.442,.442,1)
			m.uv1_offset=Vector3(.029+.5*(tile%2),.029+.5*(tile>>1),0)
			m.roughness=.34 if tile==3 else .25
			m.clearcoat_enabled=tile!=3
			m.clearcoat=.32
		mats[c]=m
	return mats[c]

func _piece(p,size,c,b=Basis.IDENTITY,shape="box"):
	var key=c+shape
	if not bits.has(key): bits[key]=[]
	bits[key].append(Transform3D(b.scaled_local(size),p))

func _flush():
	for k in bits:
		var mesh: Mesh
		match k.substr(6):
			"ball":
				mesh=SphereMesh.new()
				mesh.radial_segments=12
				mesh.rings=6
			"rod":
				mesh=CylinderMesh.new()
				mesh.height=1.
				mesh.radial_segments=16
			_: mesh=BoxMesh.new()
		mesh.material=_mat(k.left(6))
		var batch=MultiMesh.new()
		batch.transform_format=MultiMesh.TRANSFORM_3D
		batch.mesh=mesh
		batch.instance_count=bits[k].size()
		for i in bits[k].size(): batch.set_instance_transform(i,bits[k][i])
		var unit=MultiMeshInstance3D.new()
		unit.multimesh=batch
		add_child(unit)

func _rod(a,b,d,c):
	var delta=b-a
	_piece((a+b)*.5,Vector3(d,delta.length()+d*.16,d),c,Basis(Quaternion(Vector3.UP,delta.normalized())),"rod")

func _print_face(tex,pos,size,offset,span,lit=false):
	var face=MeshInstance3D.new()
	face.mesh=QuadMesh.new()
	face.mesh.size=size
	face.position=pos
	var m=StandardMaterial3D.new()
	m.albedo_texture=tex
	m.uv1_offset=Vector3(offset.x,offset.y,0)
	m.uv1_scale=Vector3(span.x,span.y,1)
	m.roughness=.92
	m.metallic_specular=0
	if lit:
		m.emission_enabled=true
		m.emission_texture=tex
		m.emission_energy_multiplier=.85
	face.material_override=m
	add_child(face)
	return face

func _board():
	for j in 10:
		var x=(-1.99 if j<5 else 1.99)-.5+(j%5)*.25
		var point=Vector3(x,1.846,-2.14)
		_turn(point,[[.093,-.104],[.093,-.09]],RED if j>=5 else INK)
		_print_face(preload("stores.png"),point+Vector3(0,0,.094),Vector2(.14,.059),Vector2(.005+.5*(j%2),.006+.2*(j>>1)),Vector2(.49,.188))
	var p=Vector3(0,1.98,-2.262)
	_piece(p,Vector3(2.26,1.49,.07),"75432d")
	_print_face(preload("lunch.png"),p+Vector3(0,0,.037),Vector2(2.165,1.4),Vector2.ZERO,Vector2.ONE)
	_piece(Vector3(0,3.25,9.067),Vector3(4.2,.72,.125),INK)
	_print_face(preload("fascia.png"),Vector3(0,3.25,9.132),Vector2(4.19,.714),Vector2(0,.247),Vector2(1,.506),true)
	_piece(p+Vector3(0,-.725,.055),Vector3(2.26,.033,.145),"744636")
	_rod(p+Vector3(-.8,-.701,.097),p+Vector3(-.67,-.701,.097),.014,IVORY)
	_piece(p+Vector3(.79,-.684,.084),Vector3(.17,.048,.077),"867768")

func _mesh(t,mat):
	t.generate_normals()
	t.index()
	var mi=MeshInstance3D.new()
	mi.mesh=t.commit()
	mi.material_override=mat
	add_child(mi)

func _turn(center,profile,c,number=-1):
	var t=SurfaceTool.new()
	t.begin(Mesh.PRIMITIVE_TRIANGLES)
	var low=profile[0][1]
	var high=low
	for pt in profile:
		low=min(low,pt[1])
		high=max(high,pt[1])
	for i in 48:
		for j in profile.size()-1:
			for k in [0,2,1,1,2,3]:
				var angle=TAU*(i+k%2)/48.
				var a=profile[j+(k>>1)]
				t.set_uv(Vector2(((i%12)+k%2)/12.,(high-a[1])/max(.001,high-low)))
				if number>=0:
					t.set_uv2(Vector2(.5+cos(angle)*a[0]/.24,.5+(high*.48-a[1])/.084) if j==3 and sin(angle)>.6 else Vector2.ZERO)
				t.add_vertex(center+Vector3(cos(angle)*a[0],a[1],sin(angle)*a[0]))
	if number<0:
		_mesh(t,_mat(c))
	else:
		var paint=ShaderMaterial.new()
		paint.shader=preload("enamel.gdshader")
		paint.set_shader_parameter("finish_map",preload("enamel.png"))
		paint.set_shader_parameter("brush",preload("painted.png"))
		paint.set_shader_parameter("tile",Vector2(number%2,number>>1)*.5)
		paint.set_shader_parameter("row",float(number))
		_mesh(t,paint)

func _soup(center,r,i):
	var t=SurfaceTool.new()
	t.begin(Mesh.PRIMITIVE_TRIANGLES)
	for k in 56:
		for v in [Vector2.ZERO,Vector2.from_angle(k*TAU/56.),Vector2.from_angle((k+1)*TAU/56.)]:
			t.set_uv(Vector2(.5,.5)+v*.5)
			t.add_vertex(center+Vector3(v.x,0,v.y)*r)
	_mesh(t,portions[i])

func _pot(p,r,h,c,idx):
	_turn(p,[[0,0],[r-.025,0],[r-.006,.011],[r,.03],[r,h-.014],[r+.008,h],[r-.006,h],[r-.009,.025],[0,.021]],c,idx)
	_turn(p,[[r-.008,h-.007],[r+.009,h-.008],[r+.012,h-.002],[r+.007,h+.004],[r-.009,h+.004],[r-.008,h-.007]],INK)
	_turn(p,[[r+.001,.036],[r+.001,.042]],RED)
	for s in [-1,1]:
		var last=p+Vector3(s*(r-.006),h-.058,-.064)
		for j in range(1,13):
			var a=j*PI/12.
			var tip=p+Vector3(s*(r-.006+.076*sin(a)),h-.058+.022*sin(a),-.064*cos(a))
			_rod(last,tip,.019,c)
			last=tip
		for z in [-.064,.064]:
			_piece(p+Vector3(s*(r-.01),h-.058,z),Vector3(.018,.049,.043),c,Basis.IDENTITY,"ball")
	if idx==2:
		_turn(p,[[r+.006,h+.006],[r+.002,h+.015],[r*.7,h+.035],[0,h+.04]],c)
		_piece(p+Vector3(0,h+.059,0),Vector3(.072,.048,.072),INK,Basis.IDENTITY,"ball")
	else:
		_soup(p+Vector3.UP*(h-.034),r-.008,idx)
		var end=p+Vector3(-r*.64,h+.207,-.05)
		_rod(p+Vector3(0,h-.057,0),end,.014,STEEL)
		_rod(end-Vector3(.005,-.009,0),end+Vector3(.045,-.06,0),.023,"57382e")
		var q=p+Vector3(0,.001,.426)
		_turn(q,[[0,0],[.073,0],[.103,.052],[.11,.062],[.103,.064],[.09,.05],[0,.018]],IVORY)
		_soup(q+Vector3.UP*.053,.092,idx)
		_turn(q,[[.104,.053],[.109,.06]],"377579")

func _tray(x,z,w,d):
	var p=Vector3(x,.926,z)
	_piece(p,Vector3(w,.012,d),STEEL)
	for s in [-1,1]:
		_piece(p+Vector3(s*w*.5,.014,0),Vector3(.008,.028,d),STEEL)
		_piece(p+Vector3(0,.014,s*d*.5),Vector3(w,.028,.008),STEEL)

func _trays():
	_tray(.105,-.05,.72,.56)
	_tray(.855,-.05,.61,.56)
	var rng=RandomNumberGenerator.new()
	rng.seed=401
	for k in 6:
		for j in 37:
			var a=j*2.4
			var rad=.011*sqrt(j)
			var pos=Vector3(.665+.19*(k%3)+cos(a)*rad,.946+.056*(1.-rad/.07),-.17+.23*(k>>1)+sin(a)*rad)
			_piece(pos,Vector3(.02,.018,.047),["d88b31","efb947","dba144"][j%3],Basis(Vector3.UP,a+rng.randf()),"ball")
	for i in MENU.size():
		var x=[-2.04,-1.32,.1,.86,1.65][i]
		var at=Vector3(x,.991,.473)
		_piece(at,Vector3(.38,.115,.008),"fff2d6")
		_piece(at-Vector3.UP*.061,Vector3(.39,.019,.05),"6d432e")
		var edges=[4.,210.,418.,621.,821.,1018.]
		_print_face(preload("cards.png"),at+Vector3(0,0,.005),Vector2(.38,.115),Vector2(.003,edges[i]/1254.),Vector2(.994,(edges[i+1]-edges[i]-5.)/1254.)).name=MENU[i][0]

func _tea():
	_tray(1.657,-.04,.802,.57)
	for i in 8:
		var p=Vector3(1.392+.174*(i%4),.933,-.163+.238*(i>>2))
		_turn(p,[[0,0],[.043,0],[.059,.11],[.054,.11],[.049,.096],[0,.01]],IVORY)
		_turn(p,[[.057,.087],[.059,.101]],"468986")
		_soup(p+Vector3.UP*.096,.052,3)
		var prev=p+Vector3(.052,.085,0)
		for j in range(1,11):
			var q=p+Vector3(.052+.032*sin(PI*j/10.),.055+.03*cos(PI*j/10.),0)
			_rod(prev,q,.009,IVORY)
			prev=q
	for i in 8:
		var p=Vector3(2.315,.921+.016*i,-.133)
		_turn(p,[[0,0],[.115,0],[.157,.033],[.155,.039],[.115,.009],[0,.009]],IVORY)
	var cup=Vector3(2.34,.922,.238)
	_turn(cup,[[0,0],[.087,0],[.084,.144],[.078,.144],[.078,.015],[0,.012]],"508486")
	for j in 12:
		var a=j*2.4
		var b=cup+Vector3(.046*cos(a),.024,.046*sin(a))
		var top=b+Vector3(.045*cos(a),.2+j*.006,.045*sin(a))
		_rod(b,top,.009,STEEL)
		_piece(top,Vector3(.034,.06,.008),STEEL,Basis(Vector3.UP,a),"ball")

	# Tea for the staff at the back of the counter.
	var base=Vector3(.42,.97,-1.98)
	_turn(base,[[0,0],[.09,0],[.127,.074],[.12,.136],[.085,.18],[.073,.18]],IVORY)
	_turn(base,[[.09,.18],[.067,.201],[.018,.212],[0,.212]],"a1d6ce")
	_piece(base+Vector3.UP*.224,Vector3(.035,.035,.035),INK,Basis.IDENTITY,"ball")
	var last=base+Vector3(.103,.15,0)
	for j in range(1,17):
		var a=j*PI/16.
		var q=base+Vector3(.103+.082*sin(a),.099+.051*cos(a),0)
		_rod(last,q,.02,IVORY)
		last=q
	_rod(base+Vector3(-.092,.075,0),base+Vector3(-.206,.18,0),.044,IVORY)
	var bowl=base+Vector3(.35,0,0)
	_turn(bowl,[[0,0],[.054,0],[.095,.079],[.089,.079],[.05,.012],[0,.012]],"a1d6ce")
	for j in 35:
		var a=j*2.4
		var r=.013*sqrt(j)
		_piece(bowl+Vector3(r*cos(a),.098-.48*r,r*sin(a)),Vector3(.022,.02,.023),"fffaf1",Basis(Vector3.UP,a),"box")
