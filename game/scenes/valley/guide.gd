extends Control
var world
const ORIGIN=Vector2(1030,541)

func pt(q:Vector2):
	return ORIGIN+q*1.04

func label(at,text,size=22,color=Color("f2eadc")):
	draw_string_outline(ThemeDB.fallback_font,at,text,HORIZONTAL_ALIGNMENT_LEFT,-1,size,5,Color("16212e"))
	draw_string(ThemeDB.fallback_font,at,text,HORIZONTAL_ALIGNMENT_LEFT,-1,size,color)

func _draw():
	if world==null: return
	draw_rect(Rect2(0,0,1920,1080),Color("101c2af8"))
	for j in 17:
		draw_line(Vector2(366,61+j*60),Vector2(1706,61+j*60),Color("1a2938"))
	for i in range(-540,541,6):
		var a=Vector2(i,world._river_z(i))
		var b=Vector2(i+6,world._river_z(i+6))
		draw_line(pt(a),pt(b),Color("5086a2"),20.)
		draw_line(pt(Vector2(i,world._ravine_z(i))),pt(Vector2(i+6,world._ravine_z(i+6))),Color("384d52"),17.)
	draw_circle(pt(world.LAKE),63,Color("4e7792"))
	for road in world.roads:
		var points=PackedVector2Array()
		for q in road.get_baked_points(): points.append(pt(q))
		draw_polyline(points,Color("acbfc8"),4,true)
	for lot in world.lots:
		draw_circle(pt(lot.p),3.7,Color("82929d"))
	for data in [[world.home,"Дом бабая"],[world.market,"Миләш"],[world.zirat,"Зират"],[Vector2(146,-338),"Лесничество"],[Vector2(-67,29),"Школа"],[Vector2(-110,-42),"Мечеть"],[Vector2(-36,-21),"Музей"],[Vector2(81,-216),"Участковый"],[Vector2(70,-439),"Овраг"],[Vector2(72,-158),"Мост"],[Vector2(46,world.PASS_Z),"Перевал"]]:
		var p=pt(data[0])
		draw_circle(p,5,Color("d4b989"))
		var offset=Vector2(10,-10)
		if data[1] in ["Музей","Мечеть","Школа","Зират"]: offset=Vector2(-82,-9)
		if data[1]=="Миләш": offset=Vector2(22,-6)
		label(p+offset,data[1],19)
	var aim=pt(world._goal()[0])
	draw_arc(aim,14,0,TAU,36,Color("ffc57a"),3,true)
	var car=pt(Vector2(world.driver.position.x,world.driver.position.z))
	draw_circle(car,8,Color("ff693f"))
	draw_line(car,car+Vector2(-sin(world.heading),-cos(world.heading))*22,Color("ff693f"),4,true)
	label(Vector2(79,106),"КАРА-УРМАН",43)
	label(Vector2(82,154),"Зимние дороги",26,Color("eac290"))
	label(Vector2(82,280),"Дом и старая улица",26)
	label(Vector2(82,329),"Заречье   "+("·  закрыто" if world.level<1 else "·  открыто"),25)
	label(Vector2(82,378),"Лес   "+("·  закрыт" if world.level<2 else "·  пешком"),25)
	label(Vector2(82,832),"R   Вернуться к дому")
	label(Vector2(82,874),"F   Фары     F4   Качество")
	label(Vector2(82,916),"Пробел   Тормоз")
	label(Vector2(82,988),"Tab   Закрыть карту",25)
	label(Vector2(1290,232),"З А Р Е Ч Ь Е",21,Color("95aec7"))
	label(Vector2(586,724),"Смотровой холм",20)
	label(Vector2(1310,911),"Оранжевая точка   ·   вы")
	label(Vector2(1310,951),"Кольцо   ·   ваша цель")
