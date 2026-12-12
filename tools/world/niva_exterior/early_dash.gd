extends Node3D
# Metres, driver facing -Z. The instrument needles, odometer and radio
# continue to belong to the factory. Only the new pods have their own pivots.
var build
var charcoal
var rubber
var black
var alloy
var silver
var ivory
var orange
var amber
var pointer = []
var running_lamp
var ignition_key
var heat = 0.0
var key_rate = 0.0
var key_swing = 0.0
var phase = 0.0

func bar(mat, a, b, depth, width):
    var line = b-a
    build.slab(mat,(a+b)*.5,Vector3(line.length()+.00015,width,depth),Basis(Vector3.BACK,atan2(line.y,line.x)))

func circle(mat, center, r, depth):
    var c = CylinderMesh.new()
    c.radial_segments = 36
    c.rings = 0
    c.height = depth
    c.top_radius = r
    c.bottom_radius = r
    build.shape(mat,c,center,Basis(Vector3.RIGHT,PI*.5))

func ring(mat, center, r, tube, segments = 36):
    var rim = TorusMesh.new()
    rim.inner_radius = r-tube
    rim.outer_radius = r+tube
    rim.rings = segments
    rim.ring_segments = 6
    build.shape(mat,rim,center,Basis(Vector3.RIGHT,PI*.5))

# Sweep a rolled lip around a rounded rectangle. Profiles begin on the
# hidden rear face and finish at the front. Normals follow the curved corners.
func pad(mat, center, w, h, depth, rounding, axes = Basis.IDENTITY):
    var st = SurfaceTool.new()
    st.begin(Mesh.PRIMITIVE_TRIANGLES)
    var bevel = minf(rounding*.68,depth*.44)
    var path = []
    for side in 4:
        var s = Vector2(1 if side in [0,3] else -1,1 if side<2 else -1)
        var corner = Vector3(s.x*(w*.5-rounding),s.y*(h*.5-rounding),0)
        for i in 5:
            var a = PI*.5*(side+i*.25)
            var n = Vector3(cos(a),sin(a),0)
            var row = []
            for p in [Vector3(0,-depth*.5,0),Vector3(0,depth*.5-bevel,0),
                Vector3(.293*bevel,depth*.5-.293*bevel,PI*.25),Vector3(bevel,depth*.5,PI*.5)]:
                row.append([corner+n*(rounding-p.x)+Vector3.BACK*p.y,n*cos(p.z)+Vector3.BACK*sin(p.z)])
            path.append(row)
    for k in path.size():
        var a = path[k]
        var b = path[(k+1)%path.size()]
        for j in 3:
            for v in [a[j],a[j+1],b[j],b[j],a[j+1],b[j+1]]:
                st.set_normal(v[1])
                st.add_vertex(v[0])
        for v in [Vector3.BACK*depth*.5,b[3][0],a[3][0]]:
            st.set_normal(Vector3.BACK)
            st.add_vertex(v)
        for v in [Vector3.FORWARD*depth*.5,a[0][0],b[0][0]]:
            st.set_normal(Vector3.FORWARD)
            st.add_vertex(v)
    st.index()
    build.shape(mat,st.commit(),center,axes)

func vent(at, radius):
    # Top-mounted grille, tipped up towards the occupants.
    var tilt = Basis(Vector3.RIGHT,deg_to_rad(18.))
    var normal = tilt.y
    for row in [[rubber,radius+.005,.022,-.007],[black,radius,.004,.004]]:
        var drum = CylinderMesh.new()
        drum.radial_segments = 48
        drum.rings = 0
        drum.top_radius = row[1]
        drum.bottom_radius = row[1]
        drum.height = row[2]
        build.shape(row[0],drum,at+normal*row[3],tilt)
    for row in [[rubber,radius,.0036],[alloy,radius+.003,.001]]:
        var lip = TorusMesh.new()
        lip.inner_radius = row[1]-row[2]
        lip.outer_radius = row[1]+row[2]
        lip.rings = 44
        lip.ring_segments = 6
        build.shape(row[0],lip,at+normal*.008,tilt)
    for d in [-1,1]:
        var grid = tilt*Basis(Vector3.UP,d*.63)
        for i in range(-4,5):
            var x = i*(radius-.003)*.212
            var half = sqrt(pow(radius-.003,2)-x*x)
            build.slab(alloy,at+grid*Vector3(x,.007+.00065*d,0),Vector3(.002,.0016,2*half),grid)

func auxiliary(at, k):
    circle(rubber,at,.023,.009)
    ring(silver,at+Vector3.BACK*.005,.021,.0011)
    circle(black,at+Vector3.BACK*.005,.019,.002)
    for j in 13:
        var a = (j-6)*.185
        var r = Vector3(sin(a),cos(a),0)
        var major = j%3==0
        bar(orange if j>10 else ivory,at+r*(.011 if major else .0135)+Vector3.BACK*.0064,
            at+r*.016+Vector3.BACK*.0064,.0007,.001 if major else .00055)
    circle(alloy,at+Vector3.BACK*.007,.0031,.002)
    # Pictograms, no invented mileage, fuel readings or lettering.
    var p = at+Vector3(0,-.009,.0065)
    if k==0:
        build.slab(ivory,p,Vector3(.006,.003,.001))
        bar(ivory,p+Vector3(0,.001,0),p+Vector3(0,.003,0),.001,.0012)
        bar(ivory,p+Vector3(-.002,.003,0),p+Vector3(.002,.003,0),.001,.00075)
        bar(ivory,p+Vector3(.002,0,0),p+Vector3(.005,.002,0),.001,.001)
        circle(ivory,p+Vector3(.0055,-.0006,0),.0007,.001)
    elif k==1:
        bar(ivory,p+Vector3.UP*.004,p+Vector3.DOWN*.002,.001,.0012)
        circle(ivory,p+Vector3.DOWN*.002,.0017,.001)
        for y in [0,.0018,.0036]:
            build.slab(ivory,p+Vector3(.0013,y,0),Vector3(.0026,.00065,.001))
    else:
        build.slab(ivory,p,Vector3(.005,.007,.001))
        build.slab(black,p+Vector3(0,.001,.0006),Vector3(.003,.002,.0008))
        bar(ivory,p+Vector3(.002,.001,0),p+Vector3(.004,.002,0),.001,.0008)
        bar(ivory,p+Vector3(.004,.002,0),p+Vector3(.004,-.003,0),.001,.0008)
    var pivot = build.pivot("Auxiliary"+str(k),at+Vector3.BACK*.008)
    pointer.append(pivot)
    build.bake(self)
    build.slab(orange,Vector3(0,.006,0),Vector3(.0011,.018,.0007))
    circle(rubber,Vector3.BACK*.001,.002,.002)
    build.bake(pivot)

func instruments():
    # Projecting upper shade with tucked-under black return and aluminium edge.
    pad(charcoal,Vector3(-.44,1.181,-.430),.464,.022,.122,.010)
    pad(black,Vector3(-.44,1.171,-.382),.433,.006,.026,.002)
    for side in [-1,1]:
        pad(charcoal,Vector3(-.44+side*.213,1.096,-.394),.021,.164,.035,.01)
    pad(black,Vector3(-.44,1.008,-.392),.435,.013,.024,.006)
    build.slab(alloy,Vector3(-.44,1.014,-.381),Vector3(.411,.0018,.002))
    for x in [-.52,-.36]:
        ring(rubber,Vector3(x,1.102,-.390),.065,.0033,56)
        ring(silver,Vector3(x,1.102,-.386),.062,.0012,56)
        ring(black,Vector3(x,1.102,-.384),.060,.0012,56)
    auxiliary(Vector3(-.612,1.128,-.395),0)
    auxiliary(Vector3(-.612,1.070,-.395),1)
    auxiliary(Vector3(-.269,1.128,-.395),2)
    for i in 2:
        var p = Vector3(-.281+.023*i,1.078,-.395)
        circle(black,p,.0085,.009)
        ring(alloy,p+Vector3.BACK*.005,.007,.0008,22)
        circle(build.surface("c57216" if i==0 else "ac2114",.09,.22),p+Vector3.BACK*.006,.006,.003)
    for x in [-.555,-.532,-.509,-.486,-.463,-.440]:
        pad(rubber,Vector3(x,1.024,-.397),.019,.014,.003,.002)
    for x in [-.555,-.532,-.463,-.440]:
        build.slab(alloy,Vector3(x,1.024,-.395),Vector3(.012,.008,.0015))
    build.bake(self)
    running_lamp = build.pivot("LampOn",Vector3(-.463,1.024,-.393))
    build.slab(amber,Vector3.ZERO,Vector3(.011,.007,.002))
    build.bake(running_lamp)
    running_lamp.visible = false

func fascia():
    # The upper instrument plane carries a compact central twin vent pod.
    for x in [-.445,.445]:
        for k in 4:
            build.slab(black,Vector3(x,1.102,-.655+.010*k),Vector3(.224,.0025,.005))
    pad(charcoal,Vector3(.10,1.103,-.508),.243,.032,.136,.013)
    for side in [-1,1]:
        vent(Vector3(.10+side*.056,1.127,-.51),.045)
    # Cassette surround with separate moulded upper and lower ledges.
    for side in [-1,1]:
        pad(rubber,Vector3(.10+side*.103,.997,-.373),.016,.065,.016,.005)
        for y in [.976,1.018]:
            circle(alloy,Vector3(.10+side*.103,y,-.365),.0032,.002)
            build.slab(black,Vector3(.10+side*.103,y,-.364),Vector3(.004,.0008,.001))
        var knob = Vector3(.1+side*.068,.997,-.349)
        ring(silver,knob,.0079,.0007,22)
        build.slab(ivory,knob+Vector3(0,.0055,.001),Vector3(.0014,.004,.001))
    pad(rubber,Vector3(.10,.960,-.373),.223,.012,.014,.005)
    # Pictographic heater graduation, ashtray, lighter and knurled fan switch.
    for j in 21:
        var x = .02+.008*j
        build.slab(orange if j>13 else ivory,Vector3(x,.926,-.374),Vector3(.002,.007 if j%5==0 else .004,.002))
    for x in [.009,.191]:
        for y in [.91,.885,.86]:
            circle(ivory,Vector3(x,y,-.374),.0016,.002)
    pad(black,Vector3(.1,.817,-.374),.133,.043,.009,.006)
    pad(charcoal,Vector3(.1,.817,-.368),.123,.034,.007,.004)
    pad(alloy,Vector3(.1,.825,-.362),.058,.006,.008,.002)
    for side in [-1,1]:
        var center = Vector3(.1+side*.092,.819,-.373)
        circle(black,center,.016,.010)
        ring(silver,center+Vector3.BACK*.006,.014,.0014)
        circle(rubber,center+Vector3.BACK*.012,.011,.018)
        circle(alloy,center+Vector3.BACK*.021,.007,.0015)
    # Radio console closes into the transmission tunnel instead of a floating box.
    pad(charcoal,Vector3(.064,.703,-.441),.253,.172,.118,.016)
    pad(black,Vector3(.064,.724,-.382),.205,.072,.008,.008)
    for k in range(-3,4):
        build.slab(rubber,Vector3(.064,.725+k*.008,-.376),Vector3(.195,.004,.012),Basis(Vector3.RIGHT,.32))
    # Fascia seam and lower passenger parcel shelf.
    pad(black,Vector3(.492,.88,-.406),.456,.009,.034,.004)
    pad(charcoal,Vector3(.49,.80,-.50),.45,.017,.19,.008)
    pad(rubber,Vector3(.49,.813,-.408),.45,.036,.012,.006)
    for x in [.279,.701]:
        pad(rubber,Vector3(x,.839,-.465),.016,.089,.115,.005)
    build.bake(self)

func steering(car):
    # The moving parent already carries the laced two-spoke wheel.
    var wheel = car.get_node("SteeringWheel")
    var face = PackedVector2Array([Vector2(-.181,-.012),Vector2(-.058,.023),
        Vector2(.058,.023),Vector2(.181,-.012),Vector2(.181,-.049),Vector2(.058,-.064),
        Vector2(-.058,-.064),Vector2(-.181,-.049)])
    var shell = SurfaceTool.new()
    shell.begin(Mesh.PRIMITIVE_TRIANGLES)
    for j in face.size():
        var a = face[j]
        var b = face[(j+1)%face.size()]
        var first = Vector3(a.x,a.y,.012)
        var second = Vector3(b.x,b.y,.012)
        var inset = Vector3.FORWARD*.027
        for v in [Vector3(0,-.018,.012),first,second,first,first+inset,second,second,first+inset,second+inset]:
            shell.add_vertex(v)
    shell.generate_normals()
    build.shape(charcoal,shell.commit(),Vector3.ZERO)
    for side in [-1,1]:
        var point = Vector3(.136*side,-.027,.013)
        pad(black,point,.061,.027,.003,.003)
        pad(silver,point+Vector3.BACK*.002,.055,.022,.003,.002)
        pad(alloy,point+Vector3.BACK*.004,.049,.016,.0015,.002)
    pad(black,Vector3(0,-.018,.0128),.089,.051,.0018,.003)
    pad(silver,Vector3(0,-.018,.0139),.032,.024,.0025,.003)
    pad(build.surface("751717",.24,.23),Vector3(0,-.018,.015),.0285,.020,.0018,.002)
    # Miniature of the car's raised sail device.
    var line = [Vector2(-9,-2),Vector2(-5,-6),Vector2(5,-6),Vector2(9,-2),
        Vector2(0,-2),Vector2(0,7),Vector2(-6,1),Vector2(0,1)]
    for i in range(1,line.size()):
        bar(silver,Vector3(line[i-1].x,line[i-1].y-18,16.3)*.001,
            Vector3(line[i].x,line[i].y-18,16.3)*.001,.0008,.0011)
    build.bake(wheel)
    # Ignition bezel on the fixed column, below the indicator switch.
    var p = Vector3(-.452,1.012,-.289)
    var tilt = Basis(Vector3.RIGHT,deg_to_rad(-28.))
    build.stud(rubber,Vector3(-.40,1.019,-.318),.056,.128,tilt*Basis(Vector3.RIGHT,PI*.5))
    circle(alloy,p,.015,.013)
    ring(silver,p+Vector3.BACK*.008,.012,.0012)
    circle(black,p+Vector3.BACK*.009,.008,.003)
    build.slab(alloy,p+Vector3(0,0,.019),Vector3(.006,.002,.022))
    pad(rubber,p+Vector3(0,-.010,.029),.025,.027,.006,.005)
    build.bake(self)
    ignition_key = build.pivot("IgnitionRing",p+Vector3(0,-.020,.030))
    ring(silver,Vector3(0,-.011,0),.012,.0012,24)
    pad(alloy,Vector3(0,-.037,0),.013,.028,.0025,.004)
    build.slab(silver,Vector3(0,-.062,0),Vector3(.005,.024,.0025))
    for k in 4:
        build.slab(alloy,Vector3(.0026,-.072+.003*k,0),Vector3(.003,.0015,.0021))
    build.bake(ignition_key)

func mount(car,cabin,vinyl_texture):
    build = cabin
    var vinyl_shader = Shader.new()
    vinyl_shader.code = cabin.CLOTH
    charcoal = cabin.upholstery(vinyl_shader,vinyl_texture,false,.30,1.05)
    rubber = cabin.surface("1a1b19",0,.66)
    black = cabin.surface("0d0e0e",0,.80)
    alloy = cabin.surface("676c66",.42,.39)
    silver = cabin.surface("b9bcb1",.71,.32)
    ivory = cabin.surface("dedac3",.03,.54)
    orange = cabin.surface("f2693d",.09,.48)
    amber = cabin.surface("b6d869")
    amber.emission_enabled = true
    amber.emission = amber.albedo_color
    amber.emission_energy_multiplier = .93
    instruments()
    fascia()
    steering(car)
    tick(0.,{})

func tick(dt,state):
    var step = clampf(dt,0.,.05)
    var live = bool(state.get("engine",false))
    var rpm = clampf(float(state.get("rpm",0))/4200.,0.,1.)
    # Auxiliary readings follow the active engine. They carry no fuel state.
    heat = move_toward(heat,1. if live else 0.,step*(.014 if live else .004))
    pointer[0].rotation.z = .93 if not live else -.22-.20*rpm
    pointer[1].rotation.z = .95-heat*.99
    pointer[2].rotation.z = .95 if not live else .95-1.9*clampf(state.get("fuel_fraction",0.),0.,1.)
    running_lamp.visible = state.get("lights",false)
    phase = fmod(phase+step*(36.+rpm*43.),TAU)
    var impulse = clampf(float(state.get("shock",0.)),0.,1.)
    var lateral = clampf(float(state.get("steering",0.))*absf(float(state.get("speed",0.))),-3.,3.)
    key_rate += step*(lateral*1.35+impulse*24.-key_swing*64.-key_rate*4.8)
    key_swing = clampf(key_swing+key_rate*step,-.52,.52)
    ignition_key.rotation.z = key_swing+(.015*sin(phase) if live else 0.)
