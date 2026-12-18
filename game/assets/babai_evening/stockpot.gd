extends Node3D
const FINISH=preload("stockpots.png")
var cap=Node3D.new()
var lifted=false
var busy=false
var plume
var rest

func build(c,index,place):
	c.add_child(self)
	position=place
	name="Stockpot"+str([12,9,7][index])
	var base=c._crop(FINISH,Vector2(.025,index/3.+.04),Vector2(.102,.24))
	base.roughness=.22
	base.cull_mode=BaseMaterial3D.CULL_DISABLED
	var black=base.duplicate()
	black.albedo_color=Color("25222a")
	var decal=c._crop(FINISH,Vector2(.01,index/3.+.012),Vector2(.98,.309))
	decal.roughness=.27
	decal.cull_mode=BaseMaterial3D.CULL_DISABLED
	var profile=[[.146,.017],[.154,.025],[.159,.041],[.162,.26],[.166,.275]]
	var t=SurfaceTool.new()
	t.begin(Mesh.PRIMITIVE_TRIANGLES)
	for i in 96:
		for j in profile.size()-1:
			for k in [0,1,2,2,1,3]:
				var angle=((i+k%2)/96.-.5)*TAU
				var row=profile[j+(k>>1)]
				t.set_uv(Vector2(clampf(.5+angle*.346,.001,.999),1.-(row[1]-.017)/.258))
				t.add_vertex(Vector3(sin(angle)*row[0],row[1],cos(angle)*row[0]))
	c._surface(t,decal,Vector3.ZERO).reparent(self,false)
	ring(c,self,[[0,0],[.112,0],[.135,.005],[.146,.017]],base)
	ring(c,self,[[.166,.275],[.161,.276],[.154,.041],[.14,.022],[0,.022]],base)
	ring(c,self,[[.16,.272],[.168,.272],[.17,.277],[.168,.281],[.16,.281],[.157,.276]],black)
	for side in [-1,1]:
		var handle=SurfaceTool.new()
		handle.begin(Mesh.PRIMITIVE_TRIANGLES)
		for i in 32:
			for j in 12:
				for k in [0,1,2,2,1,3]:
					var a=(i+k%2)*PI/32.
					var b=(j+(k>>1))*TAU/12.
					var r=.065+.011*cos(b)
					handle.set_uv(Vector2(a/PI,b/TAU))
					handle.add_vertex(Vector3(side*(.157+r*sin(a)),.221+.01*sin(b)+.016*sin(a),r*cos(a)))
		c._surface(handle,base,Vector3.ZERO).reparent(self,false)
		for z in [-.065,.065]:
			c.obj(Vector3(side*.15,.22,z),Vector3(.022,.038,.03),base,1,self)
	var soup=c._crop(preload("food.png"),Vector2(.012 if index!=1 else .512,.512 if index==2 else .012),Vector2(.47,.47))
	soup.roughness=.19
	c.obj(Vector3(0,.224,0),Vector3(.316,.004,.316),soup,2,self)
	add_child(cap)
	rest=Vector3.UP*.281
	cap.position=rest
	ring(c,cap,[[.158,-.013],[.16,-.009],[.16,0],[.17,.003],[.169,.007],[.147,.01],[.139,.021],[.115,.033],[.075,.042],[.03,.047],[0,.047]],base)
	ring(c,cap,[[.17,.002],[.172,.006],[.17,.009],[.165,.009]],black)
	ring(c,cap,[[.032,.046],[.033,.05],[.02,.054],[.018,.066],[.032,.078],[.031,.083],[.023,.087],[0,.087]],black)
	ring(c,cap,[[.008,.046],[.01,.04],[0,.04]],c.mat(c.M,3))
	var vapor=ShaderMaterial.new()
	vapor.shader=preload("tea_steam.gdshader")
	vapor.set_shader_parameter("steam",c.TEA)
	plume=c.obj(Vector3(0,.379,0),Vector3.ONE,vapor,3,self)
	plume.cast_shadow=GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	plume.hide()
	var solid=StaticBody3D.new()
	add_child(solid)
	var col=CollisionShape3D.new()
	col.shape=CylinderShape3D.new()
	col.shape.radius=.16
	col.shape.height=.28
	col.position.y=.14
	solid.add_child(col)

func ring(c,parent,profile,m):
	c._lathe(Vector3.ZERO,profile,m)
	c.get_child(-1).reparent(parent,false)

func toggle():
	if busy: return
	busy=true
	lifted=not lifted
	var t=create_tween().set_trans(Tween.TRANS_SINE).set_ease(Tween.EASE_IN_OUT)
	var high=Vector3.UP*.42
	var aside=Vector3(0,.42,.366)
	var down=Vector3(0,.014,.366)
	t.tween_property(cap,"position",high if lifted else aside,.28)
	t.parallel().tween_property(cap,"rotation:z",-.14,.24)
	if lifted: t.tween_callback(plume.show)
	t.tween_property(cap,"position",aside if lifted else high,.37)
	t.tween_property(cap,"position",down if lifted else rest,.31)
	t.parallel().tween_property(cap,"rotation:z",0.,.28)
	t.tween_property(cap,"rotation:z",.026,.044)
	t.tween_property(cap,"rotation:z",0.,.085)
	t.tween_callback(func():
		plume.visible=lifted
		busy=false)
