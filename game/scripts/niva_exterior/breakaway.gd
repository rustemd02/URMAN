extends MultiMeshInstance3D
# Nine brittle slats, two perimeter strips, and clips on the radiator carrier.
# Segments stop at their last intact clip. A failed span is physically absent
# from the draw list, so no triangle can bridge the opening.
const COLS = 20
const ROWS = 11
const PITCH = .053
const MAXIMUM = COLS*ROWS*2+COLS+1
var rest=PackedVector3Array()
var source=PackedVector3Array()
var target=PackedVector3Array()
var snapped=PackedByteArray()
var yielded=PackedByteArray()
var working=PackedVector3Array()
var failures=0

func mount():
    name="GrilleClips"
    var blade=BoxMesh.new()
    var mat=StandardMaterial3D.new()
    mat.vertex_color_use_as_albedo=true
    mat.metallic=.61
    mat.roughness=.38
    blade.material=mat
    var m=MultiMesh.new()
    m.transform_format=MultiMesh.TRANSFORM_3D
    m.use_colors=true
    m.mesh=blade
    m.instance_count=MAXIMUM
    multimesh=m
    for j in ROWS:
        for i in COLS+1:
            var y=.783+(j-5)*(.0172 if j in [0,10] else .018)
            rest.append(Vector3((i-10)*PITCH,y,-1.788))
    working=rest.duplicate()
    target=rest.duplicate()
    source=rest.duplicate()
    snapped.resize(rest.size())
    yielded.resize(rest.size())
    pose(1.)

func solve(field,instant):
    source=working.duplicate()
    yielded=snapped.duplicate()
    failures=0
    var last=0.
    for i in rest.size():
        var p=rest[i]
        var displacement=field.Displacement(p)
        var column=i%(COLS+1)
        var row=floori(float(i)/(COLS+1))
        var rib=row in [0,10]
        var crush=maxf(0.,displacement.z)
        var strain=absf(crush-last)/PITCH if column>0 else 0.
        last=crush
        var strength=sin(row*27.+column*4.77)*.029
        # The aluminium border holds longer than an ABS clip. Pressure
        # against the heat exchanger also breaks slats with little tension.
        var limit=(.319 if rib else .205)+strength
        var failed=crush>limit or (strain>(1.14 if rib else .65) and crush>.085)
        snapped[i]=1 if failed else 0
        if failed: failures+=1
        var yield_amount=smoothstep(.047,limit,crush)
        var bow=(row-5)*.0019+.009*sin(row*12.)
        var keeper=Vector3(0,bow*yield_amount,-.014*yield_amount)
        if rib: keeper.y*=.4
        target[i]=p+displacement+keeper
    if instant:
        source=target.duplicate()
        yielded=snapped.duplicate()
        pose(1.)

func member(count,a,b,thick,depth,tint,flat=false):
    var dx=b-a
    var length=dx.length()
    if length<.0001: return count
    var tangent=dx/length
    var z=tangent.cross(Vector3.RIGHT if flat else Vector3.UP).normalized()
    var lift=z.cross(tangent)
    var axis=Basis(tangent*(length+.0006),lift*thick,z*depth)
    multimesh.set_instance_transform(count,Transform3D(axis,(a+b)*.5))
    multimesh.set_instance_color(count,tint)
    return count+1

func pose(amount):
    for i in rest.size():
        working[i]=source[i].lerp(target[i],amount)
    var n=0
    var broken=snapped if amount>.46 else yielded
    for row in ROWS:
        var rib=row in [0,10]
        for col in COLS:
            var i=row*(COLS+1)+col
            var a=working[i]
            var b=working[i+1]
            if broken[i] and broken[i+1]: continue
            if broken[i] or broken[i+1]:
                # Torn end is still supported at one side.
                if broken[i]:
                    a=b+(a-b).normalized()*PITCH*.49+Vector3(0,.006*sin(i),-.014)
                else:
                    b=a+(b-a).normalized()*PITCH*.63+Vector3(0,.004*cos(i),-.013)
            if a.distance_to(b)>PITCH*1.28: continue
            n=member(n,a,b,.006 if rib else .008,.015,Color("757775") if rib else Color("151819"))
            if not rib:
                var edge=Vector3(0,.002,-.008)
                n=member(n,a+edge,b+edge,.0017,.0015,Color("3b3e40"))
    for j in COLS+1:
        if broken[5*(COLS+1)+j]: continue
        var step=Vector3(0,0,.011)
        n=member(n,working[j]+step,working[10*(COLS+1)+j]+step,.005,.009,Color("0d0e10"),true)
    multimesh.visible_instance_count=n
