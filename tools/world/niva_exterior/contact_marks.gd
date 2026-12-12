extends RefCounted
# R = cut through clear coat/primer, G = local indentation. Save a bounded replay, never texture bytes.
const WIDTH = 2048
const HEIGHT = 256
var pixels: Image
var texture: ImageTexture
var glass = []
var panes = PackedVector4Array()
var broken = 0
var dirty_shape = false
var max_force = 0.0

func _init():
    panes.resize(6)

func pane_hit(id: int, centre: Vector2, power: float):
    if power<=panes[id].z: return
    panes[id] = Vector4(centre.x,centre.y,minf(1,power),sin(centre.x*47+id)*.67)

func propagate(p: Vector3, speed: float):
    # Axial impact bends the lamp mounts and loads the bonded windscreen.
    # Door and quarter glass break locally; a door slam cannot crack the far side.
    var side = 0 if p.x<0 else 1
    var end = abs(p.z-.05)>abs(p.x)*2.12
    if p.y>1.58:
        if speed>5.: pane_hit(0 if p.z<.51 else 1,Vector2(clampf(p.x,-.45,.45),1.205 if p.z<.51 else 1.48),speed*.094)
        return
    if p.y>1.17:
        if abs(p.x)>.64:
            pane_hit(2+side+(2 if p.z>.52 else 0),Vector2(p.z,p.y),speed*.17)
        else:
            pane_hit(0 if p.z<0 else 1,Vector2(p.x,p.y),speed*.16)
        return
    if speed>=1.15:
        dirty_shape = true
        max_force = maxf(max_force,speed)
    if end:
        var front = p.z<0
        for i in 2:
            var x = (-1 if i==0 else 1)*(.622 if front else .434)
            var distance = Vector2(p.x-x,p.y-.78).length()
            if speed>2.9+distance*10.4:
                broken |= 1 << (i if front else 2+i)
        if front:
            for i in 2:
                var x=-.62 if i==0 else .62
                if speed>3.5+Vector2(x-p.x,.972-p.y).length()*12.6:
                    broken |= 1<<(4+i)
                if speed>10.9+absf(x-p.x)*6.:
                    broken |= 1<<(6+i)
        if speed>5.9:
            pane_hit(0 if front else 1,Vector2(clampf(p.x*.82,-.5,.5),1.205 if front else 1.275+.10*absf(p.x)),(speed-5.)*.155)
        if speed>9.7 and absf(p.x)>.42:
            pane_hit(2+side+(0 if front else 2),Vector2(-.18 if front else 1.21,1.30),.81)
    elif speed>2.8:
        if p.z< -1.10: broken |= 1<<(6+side)
        if p.z< -1.37 and speed>4.7: broken |= (1<<side) | (1<<(4+side))
        if p.z>1.44 and speed>4.6: broken |= 1<<(2+side)
        var glass_speed=speed*(1.-.52*smoothstep(.35,1.4,absf(p.z-.31)))
        if glass_speed>2.8: pane_hit(2+side+(2 if p.z>.52 else 0),Vector2(clampf(p.z,-.26,1.28),1.237+.08*sin(p.z*6.)),(glass_speed-2.)*.19)
        if speed>8. and p.z<-.21:
            pane_hit(0,Vector2(signf(p.x)*.50,1.205),.68)

var materials: Array[ShaderMaterial] = []
var last = Vector3.INF
var previous_speed = 0.0
var rng = RandomNumberGenerator.new()

const LIMIT = 80
const STRIDE = 10
var events = PackedByteArray()
var cuts = PackedVector4Array([Vector4.ZERO,Vector4.ZERO,Vector4.ZERO,Vector4.ZERO])

func flush():
    for mat in glass: mat.set_shader_parameter("panes",panes)
    if texture: texture.update(pixels)
    for mat in materials:
        mat.set_shader_parameter("cuts",cuts)


func restore(data: String):
    events.clear()
    panes.fill(Vector4.ZERO)
    broken = 0
    max_force = 0.
    dirty_shape = true
    cuts.fill(Vector4.ZERO)
    last = Vector3.INF
    previous_speed = 0.0
    if pixels: pixels.fill(Color.BLACK)
    if data.is_empty() or data.length() > 1068: return
    var raw = Marshalls.base64_to_raw(data)
    if raw.size()>LIMIT*STRIDE or raw.size()%STRIDE != 0: return
    events = raw
    for offset in range(0,events.size(),STRIDE):
        draw_event(offset)

func apply(p: Vector3, normal_speed: float, slide: float) -> bool:
    if normal_speed < 0.035 and abs(slide) < 0.16: return false
    if p.distance_to(last) < 0.05 and normal_speed < previous_speed+0.45: return false
    if events.size() == STRIDE*LIMIT:
        # Keep high-energy impacts when the driver keeps scraping a fence.
        var weakest = 0
        for i in range(STRIDE,events.size(),STRIDE):
            if events.decode_s16(i+6)<events.decode_s16(weakest+6): weakest=i
        if events.decode_s16(weakest+6)>=1150 and normal_speed*1000<events.decode_s16(weakest+6):
            return false
        var kept = events.slice(0,weakest)
        kept.append_array(events.slice(weakest+STRIDE))
        restore(Marshalls.raw_to_base64(kept))
    var offset = events.size()
    events.resize(offset+STRIDE)
    var values = [p.x,p.y,p.z,normal_speed,slide]
    for i in 5: events.encode_s16(offset+2*i,clampi(roundi(values[i]*1000),-32000,32000))
    draw_event(offset)
    return true

func draw_event(index):
    var p = Vector3(events.decode_s16(index),events.decode_s16(index+2),events.decode_s16(index+4))*.001
    var normal_speed = maxf(0,events.decode_s16(index+6)*.001)
    var slide = events.decode_s16(index+8)*.001
    last = p
    previous_speed = normal_speed
    propagate(p,normal_speed)
    if p.y>1.17: return
    if pixels == null:
        pixels = Image.create(WIDTH,HEIGHT,false,Image.FORMAT_RG8)
        texture = ImageTexture.create_from_image(pixels)
        for mat in materials: mat.set_shader_parameter("wear",texture)
    var end = abs(p.z-0.05)>abs(p.x)*2.12
    var offset = (8 if p.z<0 else 10) if end else (0 if p.x<0 else 4)
    var start = ceili(offset*WIDTH/12.0)
    var stop = floori((offset+(2 if end else 4))*WIDTH/12.0)-1
    var x = clampi(roundi((offset+(p.x+1 if end else p.z+2))*WIDTH/12.0),start,stop)
    var y = clampi(roundi((p.y-0.2)*HEIGHT/1.5),0,HEIGHT-1)
    var force = clampf(normal_speed/7,0,1)
    var radius = roundi(3+force*28)
    var drag = clampi(roundi(9+abs(slide)*11+force*13),9,91)
    rng.seed = x*257+y
    for i in [3,2,1]: cuts[i] = cuts[i-1]
    var length = clampf(.050+absf(slide)*.115+force*.23,.050,.81)
    var direction = -1. if slide<0 else 1.
    cuts[0] = Vector4(x/float(WIDTH),y/float(HEIGHT),direction*length,.027+force*.19+.14*length)
    for j in range(-radius,radius+1):
        for i in range(-radius,radius+1):
            var px = x+i
            var py = y+j
            if px<start or px>stop or py<0 or py>=HEIGHT: continue
            var bend = j+sin(i*.18)*radius*.11+i*.18
            var falloff = maxf(0,1.0-(i*i+bend*bend*1.6)/(radius*radius))
            if falloff <= 0: continue
            var c = pixels.get_pixel(px,py)
            c.g = maxf(c.g,falloff*falloff*force*(.64+.36*exp(-absf(bend)*.42)))
            if absf(j+.24*i+sin(i*.67)) < radius*rng.randf_range(.04,.29) and falloff > rng.randf_range(.24,.89):
                c.r = maxf(c.r,rng.randf_range(.27,.60))
            pixels.set_pixel(px,py,c)
    for k in range(2+roundi(force*6)):
        var dy = rng.randf_range(-radius*.53,radius*.53)
        var tilt = rng.randf_range(-.13,.13)
        for i in range(rng.randi_range(drag/2,drag)):
            var px = x+(i-3)*(-1 if slide<0 else 1)
            var py = y+roundi(dy+tilt*i+sin(i*.18)*.48)
            if px<start or px>stop or py<0 or py>=HEIGHT: continue
            var c = pixels.get_pixel(px,py)
            c.r = maxf(c.r,rng.randf_range(.10,.39))
            pixels.set_pixel(px,py,c)
