extends RefCounted
# Per-corner knuckle, rim and tie-rod response. The steering pivot remains
# owned by VehicleController. This correction is applied before its spin.
var wheels=[]
var suspension
var enabled=false
var mirrors
var droop=Vector2.ZERO
var prior=Vector2.ZERO
var tail
var latch=0.
var previous=0.
var age=0.
var rack
var rack_origin
var rack_shift=Vector3.ZERO
var rack_old=Vector3.ZERO

func mount(car,pivots,links):
    tail=car.get_node("NivaHatch")
    rack=car.get_node("NivaRack")
    rack_origin=rack.position
    suspension=links
    for pivot in pivots:
        var mesh=pivot.get_node("RoadWheelMesh")
        wheels.append({"hub":pivot,"mesh":mesh,"rest":mesh.transform,"seat":pivot.position,
            "load":Vector3.ZERO,"from":Vector3.ZERO,"now":Vector3.ZERO})

func solve(events,instant):
    enabled=false
    previous=latch
    prior=droop
    droop=Vector2.ZERO
    latch=0.
    rack_old=rack_shift
    rack_shift=Vector3.ZERO
    for wheel in wheels:
        wheel.from=wheel.now
        wheel.load=Vector3.ZERO
    for record in range(0,events.size(),10):
        var p=Vector3(events.decode_s16(record),events.decode_s16(record+2),events.decode_s16(record+4))*.001
        var energy=smoothstep(3.,12.,events.decode_s16(record+6)*.001)
        if energy<=0.:continue
        var slip=clampf(events.decode_s16(record+8)*.00014,-1.,1.)
        var end=absf(p.z-.05)>absf(p.x)*2.12
        if not end and absf(p.z+.38)<.51:
            var which=0 if p.x<0 else 1
            var y=1.-smoothstep(.19,.62,absf(p.y-1.18))
            var z=1.-smoothstep(.10,.51,absf(p.z+.38))
            droop[which]=maxf(droop[which],minf(1.,energy*2.7*y*z))
        if p.z>1.65:
            latch=maxf(latch,energy*(1.-smoothstep(.26,.86,absf(p.x))))
        if p.y>1.50:
            rack_shift=(rack_shift-Vector3(p.x,0,p.z).normalized()*.047*energy).limit_length(.084)
        if p.y>1.15:continue
        for wheel in wheels:
            var seat=wheel.seat
            var side=signf(seat.x)
            var force=energy
            if end:
                if signf(p.z)!=signf(seat.z):continue
                force*=.76*(1.-smoothstep(.18,.85,absf(p.x-seat.x)))
            else:
                if signf(p.x)!=side:continue
                force*=1.-smoothstep(.09,.54,absf(p.z-seat.z))
            if force<.001: continue
            # X is camber, Y is toe, Z is set-back of the hub.
            var toe=(.195 if seat.z<0 else .094)*side*(1.+slip*.53)
            var skew= -signf(seat.z)*.084 if end else slip*.061
            wheel.load=(wheel.load+force*Vector3(.191*side,toe,skew)).limit_length(.39)
    for wheel in wheels:
        if wheel.load.length_squared()>.000001:enabled=true
    age=.85 if instant else 0.
    tick(.0,1. if instant else 0.)

func tick(dt,phase):
    var motion=age<.86
    if not enabled and not motion and phase>=1. and previous==latch and rack_old==rack_shift: return
    age+=dt
    var shake=sin(age*31.)*exp(-age*6.) if age<.86 else 0.
    # A bent lower latch pulls the hatch off the rubber stops. Keep the
    # hinge line fixed and preserve the original opening/closing mechanism.
    if mirrors:mirrors.set_shader_parameter("mirror_drop",prior.lerp(droop,phase)*(1.+shake*.21))
    tail.position=Vector3(0,1.59,1.46)+Vector3(0,.007,.023+shake*.035)*lerpf(previous,latch,phase)
    rack.position=rack_origin+rack_old.lerp(rack_shift,phase)
    for i in wheels.size():
        var w=wheels[i]
        var f=w.from.lerp(w.load,phase)
        w.now=f
        if f==Vector3.ZERO:
            w.mesh.transform=w.rest
            suspension.bent[i]=Vector3.ZERO
            continue
        var support=Vector3(-f.x*.36,.033*absf(f.x),f.z)
        var inverse=w.hub.basis.inverse()
        var tilt=Basis(Vector3.UP,f.y)*Basis(Vector3.BACK,f.x*(1.+.38*shake))
        w.mesh.transform=Transform3D(inverse*tilt*w.hub.basis,inverse*support)*w.rest
        suspension.bent[i]=support
    if phase>=1.:
        rack_old=rack_shift
        previous=latch
