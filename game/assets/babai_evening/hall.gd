extends RefCounted

static func build(c):
	var plaster=c.mat(c.W,2,Vector2(2.4,1.4),.94)
	var ceiling=c.mat(c.W,2,Vector2(5.,5.),.91)
	var walnut=c.mat(c.LINEN,3,Vector2(1.,.26),.46)
	var rail=c.mat(c.LINEN,3,Vector2(3.,.13),.39)
	var brass=c.mat(c.W,3,Vector2(1.,.23),.28)
	var shade=c.get_parent().bulb.duplicate()
	shade.emission_energy_multiplier=1.28
	c.obj(Vector3(0,3.389,2.5),Vector3(10.,.034,9.8),ceiling)
	for side in [-1,1]:
		for span in [Vector2(-.715,3.37),Vector2(3.795,.53),Vector2(7.01,.78)]:
			wall(c,Vector3(4.981*side,0,span.x),span.y,-side*PI/2,plaster,walnut,rail)
		for z in [2.25,5.34]:
			c.obj(Vector3(4.983*side,3.124,z),Vector3(.036,.512,2.56),plaster)
			for k in [-1,1]:
				c.obj(Vector3(4.946*side,1.882,z+k*1.292),Vector3(.074,2.074,.095),walnut)
			c.obj(Vector3(4.956*side,2.897,z),Vector3(.068,.086,2.68),rail)
		for x in [1.23,4.65]:
			wall(c,Vector3(side*x,0,7.372),1.1,PI,plaster,walnut,rail)
		for profile in [Vector3(.158,.045,3.343),Vector3(.107,.063,3.297),Vector3(.067,.041,3.25)]:
			c.obj(Vector3(side*(4.98-profile.x*.5),profile.z,2.5),Vector3(profile.x,profile.y,9.8),plaster)
			c.obj(Vector3(0,profile.z,2.5+side*(4.875-profile.x*.5)),Vector3(9.92,profile.y,profile.x),plaster)
	for z in [.74,3.795,6.86]:
		c.obj(Vector3(0,3.284,z),Vector3(9.93,.19,.207),plaster)
		c.obj(Vector3(0,3.191,z),Vector3(9.93,.032,.24),plaster)
		for side in [-1,1]:
			c.obj(Vector3(4.814*side,3.139,z),Vector3(.278,.09,.246),plaster)
	# Timber surround at the pass, clear of the service aisle.
	for side in [-1,1]:
		c.obj(Vector3(3.37*side,1.675,-.33),Vector3(.158,3.35,.182),walnut)
		for y in [.12,2.52]:
			c.obj(Vector3(3.37*side,y,-.33),Vector3(.21,.14,.23),rail)
	c.obj(Vector3(0,2.98,-.33),Vector3(6.88,.8,.165),plaster)
	for y in [2.58,2.67,3.31]:
		c.obj(Vector3(0,y,-.32),Vector3(6.96,.073,.253),rail)
	c.obj(Vector3(0,2.615,-.19),Vector3(6.86,.014,.017),brass)
	for z in [1.36,3.14,4.88,6.31]:
		var top=Vector3(0,3.37,z)
		c.obj(top-Vector3.UP*.021,Vector3(.204,.045,.204),brass,2)
		c.obj(top-Vector3.UP*.196,Vector3(.016,.34,.016),walnut,2)
		c._lathe(top,[[.016,-.342],[.051,-.362],[.073,-.412],[.088,-.414],[.088,-.431]],brass)
		var globe=c.obj(top-Vector3.UP*.551,Vector3(.313,.296,.313),shade,1)
		globe.cast_shadow=GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
		var bounce=OmniLight3D.new()
		c.add_child(bounce)
		bounce.position=globe.position
		bounce.light_color=Color("ffd4a2")
		bounce.omni_range=3.36
		bounce.light_energy=.78
		bounce.light_size=.14
		bounce.distance_fade_enabled=true
		bounce.distance_fade_begin=8.
		bounce.distance_fade_length=3.

static func wall(c,base,width,yaw,plaster,walnut,rail):
	var basis=Basis(Vector3.UP,yaw)
	c.obj(base+Vector3.UP*2.206,Vector3(width,2.35,.038),plaster).rotation.y=yaw
	var count=ceili(width/.143)
	var w=width/count
	for i in count:
		var pos=base+basis*Vector3((i+.5)*w-width*.5,.564,.026)
		c.obj(pos,Vector3(1.121,w-.002,.041),walnut).rotation=Vector3(0,yaw,PI/2)
	for strip in [Vector3(.067,.131,.068),Vector3(1.088,.072,.062),Vector3(1.14,.033,.093)]:
		c.obj(base+basis*Vector3(0,strip.x,.039),Vector3(width,strip.y,strip.z),rail).rotation.y=yaw
