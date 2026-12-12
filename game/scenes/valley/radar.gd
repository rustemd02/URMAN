extends Control
# +Z is north in Act I. Fixed world orientation. Cache the sampled roads and refresh only at 8 Hz.
var w
var lines=[]
var hidden_by_player=false
var time=0.
var point=Vector2.ZERO
var focus=Vector2.ZERO
var angle=0.
var caption_font_size=19
const SIZE=208.
const MID=Vector2.ONE*104.
const INK=Color("142332df")
const ROAD=Color("abbabd")
const GOLD=Color("f8be74")

func setup(world):
	w=world
	mouse_filter=Control.MOUSE_FILTER_IGNORE
	for curve in w.roads:
		var pts=PackedVector2Array()
		for j in range(0,int(curve.get_baked_length())+4,4):
			pts.append(curve.sample_baked(j))
		lines.append(pts)
	set_anchors_preset(Control.PRESET_TOP_RIGHT)
	size=Vector2(SIZE,SIZE)
	position=Vector2(get_viewport_rect().size.x-SIZE-44,98)

func _process(dt):
	time-=dt
	if time>0 or not w.ready_for_input: return
	time=.125
	visible=not hidden_by_player and not w.in_menu and not w.map_open and (w.campaign or w.hint.visible) and Input.mouse_mode==Input.MOUSE_MODE_CAPTURED
	if not visible: return
	var eye=w._player_position()
	point=Vector2(eye.x,eye.z)
	focus=w._goal()[0]
	angle=w.heading
	queue_redraw()

func local(p:Vector2):
	return MID+(p-point)*(.79 if w.mode==0 else 1.24)

func _draw():
	if not w.ready_for_input: return
	draw_circle(MID,103.,INK)
	draw_arc(MID,102.,0,TAU,90,Color("d4c7a77b"),2,true)
	for line in lines:
		var prev=local(line[0])
		for p in line:
			var cur=local(p)
			if cur.distance_squared_to(MID)<9200. and prev.distance_squared_to(MID)<9200.:
				draw_line(prev,cur,ROAD,3.,true)
			prev=cur
	var rink=local(Vector2(184,66))
	if rink.distance_to(MID)<76:
		draw_rect(Rect2(rink-Vector2(12,6),Vector2(24,12)),Color("86bed4"))
		draw_line(rink-Vector2(0,6),rink+Vector2(0,6),INK,2.)
	for key in w.landmarks:
		var at=local(w.landmarks[key][0])
		if at.distance_to(MID)<92: draw_circle(at,3.3,Color("b88964"))
	for i in range(-130,131,3):
		var x=point.x+i
		var p=local(Vector2(x,w._river_z(x)))
		if p.distance_to(MID)<90: draw_circle(p,5.,Color("487d9a"))
	for z in [-160,-460]:
		var crossing=local(Vector2(72,z))
		if crossing.distance_to(MID)<90:
			draw_line(crossing-Vector2(0,8),crossing+Vector2(0,8),ROAD,4.)
	var arrow=PackedVector2Array()
	for p in [Vector2(0,-11),Vector2(7,8),Vector2(0,5),Vector2(-7,8)]: arrow.append(MID+p.rotated(-angle))
	draw_circle(MID,11.,Color("101c2ced"))
	draw_colored_polygon(arrow,Color("fff6df"))
	if w.delivery<4:
		var v=(local(focus)-MID).limit_length(90)
		draw_arc(MID+v,6.,0,TAU,20,GOLD,3.,true)
		var dist=roundi(focus.distance_to(point))
		var caption=["Миләш","Мост","Лесничество","Овраг"][w.delivery]
		if dist<9 and w.campaign:
			caption="Выйдите из машины" if w.mode==0 else "G  ·  "+["Термос","Передать","Доски","Настил"][w.delivery]
		elif dist>8: caption+="   "+str(dist)+" м"
		draw_rect(Rect2(1,212,206,32),INK)
		draw_string(ThemeDB.fallback_font,Vector2(1,235),caption,HORIZONTAL_ALIGNMENT_CENTER,206,caption_font_size,GOLD)
	draw_string(ThemeDB.fallback_font,Vector2(98,99+97),"С",HORIZONTAL_ALIGNMENT_LEFT,-1,15)
