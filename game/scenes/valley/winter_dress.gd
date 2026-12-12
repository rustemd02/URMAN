extends RefCounted
# Small-scale silhouettes use the village's existing spatial batches. A separate
# seed keeps the route, lot placements and house choices stable across revisions.
const U=Vector3.UP
const ICE="dce8f6"
var w
var rng=RandomNumberGenerator.new()
var thickets=0
var stems=0

func build(world):
	w=world
	rng.seed=12121987
	w.pieces.brush=w.pieces.board
	_van(Vector2(52.55,-11.8),3.12,false)
	_van(Vector2(79.4,-126.5),-.18,true)
	_crossing()
	_sawmill()
	_river()
	_spinney()
	_fronts()
	_verges()
	print("winter-detail copses=",thickets," stems=",stems," vans=2")

func _van(p:Vector2,angle:float,roadwork:bool):
	var van=load("res://scenes/valley/van.glb").instantiate()
	var rot=Basis(U,angle)
	var a=Vector2(rot.z.x,rot.z.z)
	var b=a.orthogonal()
	# Match pitch and roll to the contact patches on the shoulder.
	var rear=w._point(p+a*1.17)-w._point(p-a*1.17)
	var right=w._point(p+b*.73)-w._point(p-b*.73)
	rot=Basis(right.normalized(),rear.cross(right).normalized(),rear.normalized()).orthonormalized()
	var centre=w._point(p,.028)
	van.transform=Transform3D(rot,centre+rot.z*.26)
	for part in van.find_children("*","MeshInstance3D",true,false):
		part.visibility_range_end=108.
		if part.name=="Uaz" and roadwork:
			var paint=part.get_active_material(0).duplicate()
			paint.albedo_texture=load("res://scenes/valley/UazTexOrange.png")
			part.set_surface_override_material(0,paint)
	w.add_child(van)
	w._solid(centre+rot.y,Vector3(1.93,1.91,4.35),rot)
	if roadwork:
		var beacon=centre+rot*Vector3(0,1.99,-1.05)
		w._box(beacon,Vector3(.32,.08,.23),"353740",rot)
		w._glow(beacon+rot.y*.10,Vector3(.21,.14,.16),"ff7d18",rot)
		for hand in [-1,1]:
			w._drift(p+b*hand*1.06,1.24,.34,4.2,angle)
	else:
		# A soft uneven cap over the roof of the van that's been here all night.
		for dx in [-.34,.33]:
			w._batch("drift",Transform3D(rot.scaled_local(Vector3(1.12,.27,3.54)),centre+rot*Vector3(dx,1.947,.11+dx*.27)),Color(ICE).srgb_to_linear())

func _crossing():
	w._stroke(Vector2(73,-120),Vector2(79,-125),2.1,false)
	w._stroke(Vector2(79,-125),Vector2(79,-132),2.2,false)
	w._stroke(Vector2(72,-129),Vector2(77,-129),.88,false)
	for p in [Vector2(81.25,-128),Vector2(81.5,-131.6),Vector2(81.1,-124)]:
		w._drift(p,3.,1.4,4.3)
	for x in [68.,76.]:
		for z in range(-175,-143,5):
			w._glow(Vector3(x,4.79,z),Vector3(.18,.087,.055),"eca15a" if x<72 else "ed5636")
	for point in [Vector2(66.9,-124),Vector2(80.3,-131.5),Vector2(66.8,-183)]:
		w._drift(point,1.71,.76,1.33)
	# Recessed path lights outline the last safe stretch to the old footbridge.
	for j in 6:
		var p=Vector2(85,-405).lerp(Vector2(70,-439),j/6.)+Vector2(-2.55,1.08)
		var base=w._point(p)
		w._box(base+U*.54,Vector3(.14,1.12,.14),"574638")
		w._glow(base+U*1.04,Vector3(.145,.065,.145),"f1b56e")
		w._drift(p,1.23,.52,1.6)

func _sawmill():
	w._stroke(Vector2(146,-314),Vector2(146,-330),2.65,false)
	w._stroke(Vector2(146,-325),Vector2(158,-325),1.31,false)
	for x in [132,160]:
		w._fence(Vector2(x,-326),Vector2(x,-350),"525343",1.56,false)
	for j in 4:
		var p=Vector2(155,-330-j*4.8)
		w._place("logs",p,.18*j,1.35,true)
		w._drift(p+Vector2(.6,1),3.2,.65,1.86)
	# Four separate stacks with stickers between the courses of boards.
	for p in [Vector2(151,-329),Vector2(154,-327),Vector2(-37,-239),Vector2(46,-234)]:
		var base=w._point(p)
		for j in 5:
			for dx in [-1.15,1.15]:
				w._box(base+Vector3(dx,.055+j*.17,0),Vector3(.14,.11,1.22),"68533f")
			for k in 4:
				w._box(base+Vector3(.065*sin(j*6+k),.14+j*.17,(k-1.5)*.303),Vector3(3.42,.067,.29),"a57451" if (k+j)%2 else "b18a60")
		w._box(base+U*.88,Vector3(3.53,.084,1.23),ICE)
		w._solid(base+U*.42,Vector3(3.44,.9,1.2))

func _brush(a:Vector3,b:Vector3,r:float,paint:String):
	var axis=(b-a).normalized()
	var side=axis.cross(Vector3.RIGHT).normalized()
	var basis=Basis(side,axis,side.cross(axis)).scaled_local(Vector3(r,a.distance_to(b),r))
	w._batch("brush",Transform3D(basis,(a+b)*.5),Color(paint).srgb_to_linear())
	stems+=1

func _tuft(p:Vector2,h:float,berries:bool):
	var base=w._point(p,-.08)
	for i in 6:
		var angle=i*2.399+p.x
		var d=Vector3(cos(angle),0,sin(angle))
		var a=base+d*rng.randf_range(.017,.19)
		var knee=a+(U+d*.39)*h*.59
		var tip=knee+(U+d*rng.randf_range(.18,.73))*h*rng.randf_range(.17,.61)
		_brush(a,knee,.024,"624b41" if berries else "89745a")
		_brush(knee,tip,.017,"865240" if berries else "a29273")
		if berries:
			var fork=knee+(tip-knee).rotated(U,1.3)*.69
			_brush(knee,fork,.015,"804437")
			if i%2: _brush(tip,tip+U*.055,.08,"9f3522")
		elif i%2: _brush(tip,tip+(tip-knee).normalized()*.134,.041,"705342")

func _river():
	# Dark stone showing below snow, and old seed heads at the waterline.
	for i in 142:
		var x=rng.randf_range(-306,322)
		if absf(x-72)<8: continue
		var s=1 if i%2 else -1
		var p=Vector2(x,w._river_z(x)+s*rng.randf_range(12.45,14.4))
		var size=Vector3(rng.randf_range(.8,2.1),rng.randf_range(.61,1.24),rng.randf_range(.86,1.87))
		var centre=w._point(p,-.08)
		var rot=Basis(U,x)
		w._batch("drift",Transform3D(rot.scaled_local(size),centre),Color("51505a").srgb_to_linear())
		w._batch("drift",Transform3D(rot.scaled_local(size*Vector3(.98,.65,.92)),centre+U*size.y*.25),Color(ICE).srgb_to_linear())
		if i%3: _tuft(p+Vector2(1.,s*.43),rng.randf_range(.54,1.31),false)
	for j in 96:
		var angle=TAU*j/96.
		var p=w.LAKE+Vector2(cos(angle)*63,sin(angle)*68)
		if absf(p.y-66)<4. or w._lake_distance(p)<.98: continue
		_tuft(p,rng.randf_range(.61,1.13),false)
		_tuft(p+Vector2(.51,-.14),.7,false)
		if j%3==0: w._drift(p,3.36,.71,2.97)
	w._bench(Vector2(133,69.5))
	w._bench(Vector2(133,62.2))

func _spinney():
	# Rows across open ground break the sightline between the old and new
	# districts. Keep the two road approaches, the pier and central views open.
	for data in [
		[-329,-87,-151,-122,10],[-126,-119,50,-132,8],[100,-128,295,-93,9],
		[-260,-191,-5,-192,12],[93,-186,314,-211,8],[-254,-285,-280,-402,20],
		[-164,-393,57,-386,11],[114,-382,221,-360,15],[165,-345,272,-270,7],
		[-86,-259,-106,-317,6],[-19,-282,87,-301,6],[181,-234,158,-288,6],
		[-382,-12,-397,157,12],[-324,219,-206,257,8],[-300,91,-253,6,6],
		[-209,144,-169,117,6],[-208,366,-44,393,8],[23,269,118,282,7],
		[248,282,327,211,12],[344,110,336,-61,9],[145,144,259,135,6],
		[272,117,286,-14,5],[224,-22,157,-9,4],[126,78,132,126,4],
		[-57,100,-90,125,4],[-87,254,-160,208,5],[15,188,78,150,4]]:
		var a=Vector2(data[0],data[1])
		var b=Vector2(data[2],data[3])
		var n=(b-a).normalized().orthogonal()
		for i in int(a.distance_to(b)/2.1):
			var p=a.lerp(b,(i*2.1)/a.distance_to(b))
			if sin(i*.23+data[1])<-.69: continue
			for j in 2:
				var pos=p+n*(sin(i*.1)*4.+rng.randf_range(-data[4],data[4]))+Vector2(rng.randf_range(-1.,1.),rng.randf_range(-1.,1.))
				var f=w._field(pos)
				if f.r<4.2 or f.g<2.8 or absf(pos.y-w._river_z(pos.x))<15. or w._lake_distance(pos)<1.07: continue
				if not w._vacant(pos,1.65): continue
				var kind="linden" if rng.randf()<.26 else "fir"
				var size=rng.randf_range(5.5,15.8)+2.*cos(i*.22)
				w._batch(kind,Transform3D(Basis(U,pos.x).scaled(Vector3.ONE*size),w._point(pos,-.13)))
				thickets+=1

func _fronts():
	for i in w.lots.size():
		var lot=w.lots[i]
		var f=lot.front
		var b=f.orthogonal()
		var edge=lot.p+f*6.66
		var rot=Basis(U,atan2(f.x,f.y))
		# Individual wickets live beside the clear driveway.
		if not lot.far and i%3==0:
			var lamp=w._point(edge+b*3.86,2.03)
			w._box(lamp-U*.15,Vector3(.28,.11,.28),"494138",rot)
			w._glow(lamp,Vector3(.18,.22,.18),"f5af5d",rot)
			w._box(lamp+U*.16,Vector3(.3,.11,.3),ICE,rot)
			w.lamp_positions.append(lamp+Vector3(f.x,0,f.y)*.45)
		if i%4!=3:
			var anchor=edge-b*rng.randf_range(3.,7.1)+f*.77
			for j in 3:
				var p=anchor+b*(j*.62)+f*rng.randf_range(-.24,.29)
				if w._field(p).r>.55: _tuft(p,rng.randf_range(.8,1.54),true)
		if i%3==1:
			var p=edge-b*7.7-f*1.35
			w._place("spruce",p,i*2.54,rng.randf_range(2.6,4.7)/w.bounds.spruce.size.y)
			w._drift(p,2.52,.62,2.21)
		if lot.far: continue
		# Narrow snow-covered beds break up the bare stripes down side fences.
		for j in 3:
			var p=lot.p+b*8.83-f*j*2.2
			w._drift(p,1.1,rng.randf_range(.6,1.04),3.7,atan2(f.x,f.y))

func _verges():
	for index in [1,2,5,6,7,11,12]:
		var path=w.roads[index]
		for i in range(13,int(path.get_baked_length())-4,9):
			var p=path.sample_baked(i)
			var n=(path.sample_baked(i+1)-path.sample_baked(i-1)).normalized().orthogonal()
			if absf(p.y-w._river_z(p.x))<25.: continue
			for hand in [-1,1]:
				var q=p+n*hand*(absf(w._field(p).r)+1.55)
				var field=w._field(q)
				if field.r<.84 or field.g<1.6 or not w._vacant(q,.5): continue
				if i%5==0:
					var centre=w._point(q)
					var axis=Basis(U,-n.angle())
					w._box(centre+U*.57,Vector3(.134,1.17,.094),"c3c4c0",axis)
					w._box(centre+U*.96,Vector3(.145,.26,.1),"292d35",axis)
					w._glow(centre+U*.96,Vector3(.087,.139,.108),"cd6235" if hand==1 else "cfb59a",axis)
					w._drift(q,1.15,.66,1.23)
				else:
					_tuft(q,rng.randf_range(.48,.96),false)
					if i%3==1: _tuft(q+n*hand*.49,.78,false)
