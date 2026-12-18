extends Node3D
# All countertop heights in metres relative to the tiled floor.
const STEEL="9ca6a4"
const INK="18373a"
const IVORY="fff0c9"
const RED="913529"
const MENU=[["Токмач","300 г",95],["Азу по-татарски","250 г",185],["Эчпочмак","100 г",65],["Чак-чак","70 г",55],["Чай с молоком","200 мл",30]]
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
		_pot(Vector3(-2.04+.72*i,.92,-.10),[.245,.221,.191][i],[.35,.29,.26][i],["e1e9ce","a1d6ce","e7bc6d"][i],["047","052","061"][i],i)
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

func _label(words,pos,height,c,yaw=0.):
	var l=Label3D.new()
	l.text=words
	l.modulate=Color(c)
	l.font_size=84
	l.pixel_size=height/64.
	l.outline_size=0
	l.position=pos
	l.rotation.y=yaw
	l.double_sided=false
	l.texture_filter=BaseMaterial3D.TEXTURE_FILTER_LINEAR_WITH_MIPMAPS
	add_child(l)
	return l

func _board():
	var stores=["Рис","Гречка","Пшено","Мука","Соль","Чай","Сахар","Какао","Корица","Кофе"]
	for j in 10:
		var x=(-1.99 if j<5 else 1.99)-.5+(j%5)*.25
		var point=Vector3(x,1.846,-2.14)
		_turn(point,[[.093,-.104],[.093,-.09]],RED if j>=5 else INK)
		_label(stores[j],point+Vector3(0,0,.097),.023,INK)

	var p=Vector3(0,1.98,-2.262)
	_piece(p,Vector3(2.26,1.49,.07),"75432d")
	_piece(p+Vector3(0,0,.041),Vector3(2.165,1.40,.018),INK)
	_label("М Е Н Ю",p+Vector3(0,.52,.056),.127,"ffc784")
	for i in MENU.size():
		var y=.272-.206*i
		_label(MENU[i][0],p+Vector3(-.96,y,.057),.078,IVORY).horizontal_alignment=HORIZONTAL_ALIGNMENT_LEFT
		_label(MENU[i][1],p+Vector3(.375,y,.057),.067,"e8e1c4")
		_label(str(MENU[i][2])+" ₽",p+Vector3(.93,y,.057),.079,"ffd197").horizontal_alignment=HORIZONTAL_ALIGNMENT_RIGHT
		_piece(p+Vector3(0,y+.112,.053),Vector3(1.95,.004,.003),"739381")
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

func _turn(center,profile,c):
	var t=SurfaceTool.new()
	t.begin(Mesh.PRIMITIVE_TRIANGLES)
	for i in 48:
		for j in profile.size()-1:
			for k in [0,2,1,1,2,3]:
				var angle=TAU*(i+k%2)/48.
				var a=profile[j+(k>>1)]
				t.add_vertex(center+Vector3(cos(angle)*a[0],a[1],sin(angle)*a[0]))
	_mesh(t,_mat(c))

func _soup(center,r,i):
	var t=SurfaceTool.new()
	t.begin(Mesh.PRIMITIVE_TRIANGLES)
	for k in 56:
		for v in [Vector2.ZERO,Vector2.from_angle(k*TAU/56.),Vector2.from_angle((k+1)*TAU/56.)]:
			t.set_uv(Vector2(.5,.5)+v*.5)
			t.add_vertex(center+Vector3(v.x,0,v.y)*r)
	_mesh(t,portions[i])

func _pot(p,r,h,c,serial,idx):
	_turn(p,[[0,0],[r-.025,0],[r-.006,.011],[r,.03],[r,h-.014],[r+.008,h],[r-.006,h],[r-.009,.025],[0,.021]],c)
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
	# Individual strokes follow the curvature, with small vertical offsets.
	var digits="№"+serial
	for j in digits.length():
		var a=(j-1.5)*.035/r
		_label(digits[j],p+Vector3(sin(a)*(r+.003),h*.49+.002*sin(j*4.),cos(a)*(r+.003)),.047,INK,a).rotation.z=.04*sin(j+idx)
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

func _pie(p,a):
	var t=SurfaceTool.new()
	t.begin(Mesh.PRIMITIVE_TRIANGLES)
	var layers=[[.097,0],[.108,.019],[.081,.043],[.018,.063],[.014,.042]]
	for side in 3:
		var u=Vector3.BACK.rotated(Vector3.UP,a+TAU*side/3.)
		var v=u.rotated(Vector3.UP,TAU/3.)
		for j in layers.size()-1:
			for k in [0,1,2,2,1,3]:
				var ring=layers[j+(k>>1)]
				var d=(u if k%2==0 else v)*ring[0]
				t.set_uv(Vector2(.5,.5)+Vector2(d.x,d.z)*4.45)
				t.add_vertex(p+d+Vector3.UP*ring[1])
		for j in 7:
			_piece(p+u*(.018+.012*j)+Vector3.UP*(.063-.0047*j),Vector3(.013,.012,.014),"d58a36",Basis.IDENTITY,"ball")
	_piece(p+Vector3.UP*.046,Vector3(.027,.016,.027),"643518",Basis.IDENTITY,"ball")
	_mesh(t,portions[2])

func _trays():
	_tray(.105,-.05,.72,.56)
	for i in 3:
		for j in 2:
			_pie(Vector3(-.12+.223*i,.933,-.185+.231*j),.34*i+.93*j)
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
		_piece(at,Vector3(.38,.115,.008),IVORY)
		_piece(at-Vector3.UP*.061,Vector3(.39,.019,.05),"6d432e")
		_label(MENU[i][0],at+Vector3(0,.021,.005),.025,INK)
		_label(str(MENU[i][2])+" ₽",at+Vector3(0,-.026,.005),.029,RED)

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
