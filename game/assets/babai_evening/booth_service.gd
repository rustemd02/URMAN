extends Node
var cafe
var seats=[]
var chosen
var occupied
var controller
var original
var view
var overlay
var ready_to_order=false
var returning=false
var look=Vector2.ZERO
var base_rotation=Vector3.ZERO
var courses={}
var saved_physics
var saved_input
var menu=true
const TITLES=["Өчпочмак","Токмачлы аш","Татарча азу"]
const TITLES_RU=["Эчпочмак","Суп с лапшой","Азу по-татарски"]
const PAD_ORDERS=[JOY_BUTTON_DPAD_LEFT,JOY_BUTTON_DPAD_UP,JOY_BUTTON_DPAD_RIGHT]

func configure(parent):
	cafe=parent
	for z in [2.25,5.34]:
		for side in [-1,1]:
			seats.append({"z":z,"side":side,"pos":Vector3(-3.33,.55,z+side*.74)})
			for place in [-1,1]:
				seats.append({"z":z,"side":side,"pos":Vector3(3.04+place*.41,.55,z+side*.72)})
	for side in [-1,1]:
		for x in [.16,.98]:
			seats.append({"z":3.68,"side":side,"pos":Vector3(x,.55,3.68+side*.72)})
	overlay=Label.new()
	cafe.prompt.get_parent().add_child(overlay)
	overlay.set_anchors_preset(Control.PRESET_CENTER_BOTTOM)
	overlay.offset_left=-325
	overlay.offset_right=325
	overlay.offset_top=-92
	overlay.offset_bottom=-10
	overlay.horizontal_alignment=HORIZONTAL_ALIGNMENT_CENTER
	overlay.grow_horizontal=Control.GROW_DIRECTION_BOTH
	overlay.grow_vertical=Control.GROW_DIRECTION_BEGIN
	overlay.mouse_filter=Control.MOUSE_FILTER_IGNORE
	overlay.add_theme_font_size_override("font_size",25)
	overlay.vertical_alignment=VERTICAL_ALIGNMENT_CENTER
	var panel=StyleBoxFlat.new()
	panel.bg_color=Color("211a16ee")
	panel.content_margin_left=16
	panel.content_margin_right=16
	panel.set_corner_radius_all(10)
	overlay.add_theme_stylebox_override("normal",panel)
	overlay.add_theme_color_override("font_color",Color("fff0d6"))
	overlay.add_theme_constant_override("outline_size",0)
	overlay.hide()

func offer(cam):
	chosen=null
	var eye=cafe.to_local(cam.global_position)
	if eye.x< -3.: return false
	var ray=cafe.global_basis.inverse()*(-cam.global_basis.z)
	var score=.885
	for seat in seats:
		var delta=seat.pos-eye
		if delta.length()>2.65 or abs(delta.z)>1.24: continue
		if seat.pos.x<0 and eye.x> -1.05: continue
		if seat.pos.x>0 and (eye.z-seat.z)*seat.side<.18: continue
		var dot=delta.normalized().dot(ray)
		if dot>score:
			score=dot
			chosen=seat
	return chosen!=null

func sit(cam):
	if occupied or chosen==null: return
	controller=cam.get_parent()
	while controller and not controller is CharacterBody3D: controller=controller.get_parent()
	if not controller: return
	original=cam
	saved_physics=controller.is_physics_processing()
	saved_input=controller.is_processing_unhandled_input()
	controller.set_physics_process(false)
	controller.set_process_unhandled_input(false)
	controller.velocity=Vector3.ZERO
	occupied=chosen
	menu=true
	look=Vector2.ZERO
	view=Camera3D.new()
	view.add_to_group("canteen_seat_camera")
	cafe.add_child(view)
	view.global_transform=cam.global_transform
	view.fov=cam.fov
	view.environment=cam.environment
	view.cull_mask=cam.cull_mask
	view.current=true
	var x=occupied.pos.x
	var pos=Vector3(-3.36 if x<0 else x,1.22,occupied.z+occupied.side*.708)
	base_rotation=Transform3D(Basis.IDENTITY,pos).looking_at(Vector3(-3.79 if x<0 else x,.836,occupied.z)).basis.get_euler()
	var t=create_tween().set_trans(Tween.TRANS_SINE).set_ease(Tween.EASE_IN_OUT)
	t.tween_property(view,"position",pos,.55)
	t.parallel().tween_property(view,"basis",Basis.from_euler(base_rotation),.55)
	t.parallel().tween_property(view,"fov",64.,.55)
	t.tween_callback(func():
		ready_to_order=true
		refresh())

func refresh():
	overlay.show()
	var active=courses.get(occupied.pos)
	var titles=TITLES if cafe.tatar_dishes else TITLES_RU
	var stand_hint=cafe.back_hint+" "+cafe.ui("Встать","Тору")
	if active:
		overlay.text=titles[active.index]+"    ·    "+cafe.interact_hint+" "+cafe.ui("Съесть","Ашап бетерү")+"     "+stand_hint
	elif menu:
		var keys=["[←]","[↑]","[→]"] if cafe.gamepad else ["[1]","[2]","[3]"]
		var dishes=PackedStringArray()
		for i in titles.size(): dishes.append(keys[i]+" "+titles[i])
		var order_hint="Заказ на крестовине" if cafe.gamepad else "Нажмите цифру для заказа"
		overlay.text="     ".join(dishes)+"\n"+cafe.ui(order_hint+"     ","")+stand_hint
	else:
		overlay.text=cafe.interact_hint+" Меню     "+stand_hint

func stand():
	if returning or not ready_to_order: return
	ready_to_order=false
	returning=true
	overlay.hide()
	var t=create_tween().set_trans(Tween.TRANS_SINE).set_ease(Tween.EASE_IN_OUT)
	t.tween_property(view,"global_transform",original.global_transform,.44)
	t.parallel().tween_property(view,"fov",original.fov,.44)
	t.tween_callback(restore)

func restore():
	if is_instance_valid(original): original.current=true
	if is_instance_valid(controller):
		controller.set_physics_process(saved_physics)
		controller.set_process_unhandled_input(saved_input)
	if is_instance_valid(view): view.queue_free()
	occupied=null
	ready_to_order=false
	returning=false

func handle(e):
	if e is InputEventMouseMotion:
		if ready_to_order and Input.mouse_mode==Input.MOUSE_MODE_CAPTURED:
			look.x=clampf(look.x-e.screen_relative.x*.0024,-1.45,1.45)
			look.y=clampf(look.y-e.screen_relative.y*.0024,-.79,.95)
			view.rotation=base_rotation+Vector3(look.y,look.x,0)
		return true
	if not ready_to_order: return false
	var choice=-1
	if e is InputEventKey and e.pressed and not e.echo:
		choice=[KEY_1,KEY_2,KEY_3].find(e.physical_keycode)
	elif e is InputEventJoypadButton and e.pressed:
		choice=PAD_ORDERS.find(e.button_index)
	if choice>=0 and menu and not courses.has(occupied.pos):
		order(choice)
	elif cafe.action_pressed(e,"interact"):
		if courses.has(occupied.pos):
			courses[occupied.pos].node.queue_free()
			courses.erase(occupied.pos)
		menu=true
		refresh()
	elif cafe.action_pressed(e,"carry_use") or cafe.action_pressed(e,"ui_cancel"):
		stand()
	else: return false
	return true

func order(index):
	if not ready_to_order or courses.has(occupied.pos): return
	var x=occupied.pos.x
	# The window booth has a napkin holder and tea on its entrance side.
	# Leave room for the full 117 mm dish radius, also opposite the menu.
	var plate_x=x
	if x<0:
		plate_x=-3.92 if occupied.side>0 else -3.75
	var on_tray=x>3
	var place=Vector3(plate_x,.815 if on_tray else .801,occupied.z+occupied.side*(.205 if on_tray else .244))
	var meal=Node3D.new()
	cafe.add_child(meal)
	meal.position=place
	courses[occupied.pos]={"node":meal,"index":index}
	var start=cafe.get_child_count()
	var china=cafe.mat(cafe.M,0,Vector2.ONE,.23)
	var h=.021 if index==0 else .069
	cafe._lathe(place,[[0,0],[.067,0],[.074,.006],[.115,h],[.117,h+.005],[.111,h+.005],[.065,.01],[0,.01]],china)
	cafe._lathe(place,[[.115,h],[.117,h+.004],[.116,h+.005]],cafe.mat(cafe.W,3))
	if index==0:
		cafe._pastry(place+Vector3.UP*.014,.35)
		cafe.pies.pop_back()
	else:
		var food=cafe._crop(preload("food.png"),Vector2(.012 if index==1 else .512,.012),Vector2(.47,.47))
		cafe.obj(place+Vector3.UP*.059,Vector3(.207,.005,.207),food,2)
	while cafe.get_child_count()>start:
		cafe.get_child(start).reparent(meal,true)
	meal.position+=Vector3.UP*.15
	create_tween().tween_property(meal,"position",place,.36).set_trans(Tween.TRANS_SINE)
	refresh()
