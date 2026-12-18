shader_type spatial;
// x = sash plus the stable room ID, y = drapery plus fabric colour, z = sill, w = resident.
varying flat vec4 room_data;
uniform sampler2D shadows_atlas : filter_linear, repeat_disable;
uniform sampler2D veneer : source_color, filter_linear_mipmap, repeat_enable;
uniform vec2 film = vec2(1.,0.);
uniform float dread = 0.0;
uniform vec3 watcher_target;
varying float gaze;
varying float rise;
varying vec2 pane_metres;
uniform sampler2D droplets : source_color, filter_linear_mipmap, repeat_disable;
uniform sampler2D linen : source_color, filter_linear_mipmap, repeat_disable;
varying vec3 pane_right;
varying vec3 pane_up;
varying float seed_value;
void vertex() {
	vec3 to_player = watcher_target - MODEL_MATRIX[3].xyz;
	float lateral = dot(to_player,normalize(MODEL_MATRIX[0].xyz));
	float depth = max(0.5,dot(to_player,normalize(MODEL_MATRIX[2].xyz)));
	gaze = lateral / length(vec2(lateral, depth));
	rise = clamp(to_player.y / max(1.0,length(to_player)), -0.5, 0.5);
	pane_metres = vec2(length(MODEL_MATRIX[0].xyz),length(MODEL_MATRIX[1].xyz));
	pane_right = normalize(MODELVIEW_MATRIX[0].xyz);
	pane_up = normalize(MODELVIEW_MATRIX[1].xyz);
	room_data=INSTANCE_CUSTOM;
	seed_value=fract(fract(INSTANCE_CUSTOM.x)*59.35);
}
float inside(float distance_to_edge, float aa) {
	return 1.0-smoothstep(-aa,aa,distance_to_edge);
}

float box(vec2 p,vec2 size,float aa) {
	vec2 d=abs(p)-size;
	return inside(max(d.x,d.y),aa);
}

// Profile of objects on the inside sill, behind the glass but in front of the textile.
float sill(vec2 p, int kind, float aa, float seed) {
	if(kind==0 || p.y<0.42) return 0.;
	if(kind==4){
		// 4 m by 2 m orthographic viewport. Keep the sleeping cat clear of
		// the two residents, even when the viewer walks past at an angle.
		vec2 local=(p-vec2(.5,1.012))*vec2(.96,1.34);
		vec2 uv=vec2(.5,.805)+local*vec2(.25,.5)/1.14;
		return texture(shadows_atlas,uv).a;
	}
	vec2 q=vec2(p.x-(seed>.5 ? .755 : .245),.99-p.y);
	if(kind==1){
		float pot=inside(abs(q.x)-.078-.21*q.y,aa)*inside(q.y-.133,aa);
		pot=max(pot,box(q-vec2(0,.134),vec2(.115,.015),aa));
		q.y-=.134;
		for(int i=0;i<7;i++){
			float angle=float(i)*.426-1.28+.13*sin(float(i)*2.1+seed*9.);
			vec2 axis=vec2(sin(angle),cos(angle));
			float h=dot(q,axis);
			float w=dot(q,vec2(axis.y,-axis.x));
			float top=.19+.12*cos(angle)+.035*sin(seed*16.+float(i)*4.);
			float blade=sin(3.14159*clamp(h/top,0.,1.))*.038;
			pot=max(pot,inside(abs(w-.019*sin(10.*h))-blade,aa)*step(.001,h)*step(h,top));
		}
		return pot;
	}
	if(kind==2){
		float lamp=box(q-vec2(0,.02),vec2(.097,.021),aa);
		lamp=max(lamp,box(q-vec2(0,.151),vec2(.011,.14),aa));
		float shade=inside(abs(q.x)-.159+(q.y-.24)*.39,aa)*inside(abs(q.y-.315)-.076,aa);
		return max(lamp,shade*.43);
	}
	float books=box(q-vec2(0,.035),vec2(.17,.032),aa);
	books=max(books,box(q-vec2(.026,.093),vec2(.15,.021),aa));
	return max(books,box(q-vec2(-.031,.137),vec2(.117,.023),aa));
}

// A recessed set on the low cabinet. The case and tube have different
// depths, so their edges shift against the lace when passing the window.
vec4 receiver(vec2 p, vec2 sight, float aa) {
	vec2 q=(p-vec2(.285,.714))*vec2(.96,1.33)+sight*.162;
	if(abs(q.x)>.6 || q.y<-.65) return vec4(0.);
	vec3 grain=texture(veneer,q.yx*vec2(2.6,.95)).rgb;
	float stand=box(q-vec2(0.,.352),vec2(.287,.151),aa);
	float drawer=box(q-vec2(0.,.276),vec2(.263,.05),aa);
	float pull=box(q-vec2(0.,.276),vec2(.047,.006),aa);
	float shelf=box(q-vec2(0.,.202),vec2(.315,.018),aa);
	float body=box(q,vec2(.249,.183),aa);
	float trim=box(q,vec2(.238,.17),aa);
	float base=box(q-vec2(.04,-.187),vec2(.061,.017),aa);
	float aerial=inside(abs(abs(q.x-.04)+.55*(q.y+.2))-.003,aa)
		*inside(abs(q.y+.337)-.14,aa);
	vec3 wood=vec3(.014,.007,.004)+grain*.071;
	vec3 rgb=mix(wood,vec3(.009,.014,.017),trim);
	rgb+=vec3(.035,.047,.05)*shelf+grain*.14*drawer+vec3(.17,.13,.076)*pull;
	float runner=inside(abs(q.x)-.24,aa)*inside(abs(q.y-.214)-.017-.005*cos(q.x*155.),aa);
	rgb+=vec3(.15,.16,.17)*runner*(.77+.22*sin(190.*q.x));
	vec2 panel=q-vec2(.198,-.044);
	for(int i=0;i<2;i++){
		vec2 knob=panel+vec2(0.,float(i)*.068);
		float metal=inside(length(knob)-.023,aa);
		float inset=inside(length(knob-vec2(.002,.004))-.019,aa);
		rgb+=vec3(.16,.18,.19)*max(0.,metal-inset);
	}
	float grille=box(panel-vec2(0.,.121),vec2(.024,.068),aa);
	rgb+=grille*(.013+.011*cos(310.*q.y));
	vec2 v=(q+vec2(.037,0.)-sight*.012)*vec2(5.62,7.15);
	v*=1.+.045*dot(v,v);
	float screen=inside(length(max(abs(v)-vec2(.78,.73),vec2(0.)))-.205,aa*6.);
	float roll=fract(q.y*2.4+TIME*.89);
	float line=exp(-pow(abs(roll-.5)*17.,2.));
	float noise=fract(sin(dot(floor(v*vec2(63.,56.)),vec2(38.1,17.1))+floor(TIME*19.))*738.4);
	v.x+=dread*.21*line*(noise-.4);
	// A figure crosses the monochrome picture as the shot changes.
	float actor=mod(film.y,2.)<1. ? .25 : .75;
	vec2 picture=vec2(actor,.275)+(v+vec2(.44*sin(film.y*4.5),-.18))*vec2(.078,.131);
	float movie=texture(shadows_atlas,picture).a;
	float video=(1.-movie*.67)*(.82+.18*cos(v.y*53.))+.16*noise+line*.25;
	vec3 phosphor=vec3(.38,.74,1.14)*film.x*video*(1.9-.38*dot(v,v));
	rgb=mix(rgb,phosphor,screen);
	return vec4(rgb,max(max(body,shelf),max(stand,max(base,aerial))));
}

void fragment() {
	vec2 p = UV;
	float k = seed_value;
	int frame_id=int(floor(room_data.x));
	int drape=int(room_data.y);
	int decor=int(room_data.z);
	int resident=int(room_data.w);
	bool television=resident==3;
	bool tv_house=resident>=3;
	float bounce=television ? 1. : (resident==4 ? .78 : .51);
	if(resident>3) resident=0;
	if(television) resident=1;
	float aa=clamp(fwidth(p.x)*.64,.001,.04);
	float aa_y=clamp(fwidth(p.y)*.64,.001,.04);
	// Raindrops stay on the glass. The curtain sits 6 cm behind it,
	// with a second, deeper plane for the diffuse light in the room.
	vec3 weights = vec3(0.2126,0.7152,0.0722);
	float wet = dot(texture(droplets,p).rgb,weights);
	float relief = wet-dot(textureLod(droplets,p,4.0).rgb,weights);
	vec2 sight = vec2(-dot(VIEW,pane_right),dot(VIEW,pane_up))/max(0.32,dot(VIEW,NORMAL));
	vec2 fabric_uv = p+sight*vec2(0.062,0.046)+relief*vec2(0.026,-0.017);
	float pleat=sin(fabric_uv.x*(39.+23.*k)+.7*sin(4.*fabric_uv.y+6.*k));
	vec2 cloth_uv=1.-abs(1.-abs(fabric_uv*vec2(.75+.32*k,1.)+vec2(.13*k+.009*pleat,0.)));
	if (k>0.5) { cloth_uv.x = 1.0-cloth_uv.x; }
	float textile = dot(texture(linen,cloth_uv).rgb,weights);
	vec2 d = p + sight*vec2(0.21,0.15) - vec2(0.18 + 0.64*k, television ? 0.74 : 0.26+0.29*k);
	float glow = 0.29 + 1.24/(1.0+9.0*dot(d,d));
	glow += 0.21*(1.0-smoothstep(0.0,0.48,length(p-vec2(1.0-k,0.8))));
	if(tv_house) glow*=mix(1.,film.x,bounce);
	// Fabric transmits the room light through deep and shallow pleats.
	float edge = min(p.x,1.0-p.x);
	float x=fabric_uv.x;
	float y=fabric_uv.y;
	float cloth=0.;
	float hem=0.;
	float gap=min(x,1.-x);
	float fold=.8+.2*pleat;
	vec3 dye=mix(vec3(.69,.78,.76),vec3(.95,.52,.34),fract(fract(room_data.y)*5.));
	if(drape==1){
		// Side panels pulled in at the ties, widening again at the sill.
		hem=gap-(.105+.14*k+.52*abs(y-.63)+.012*pleat);
		cloth=inside(hem,aa);
	}else if(drape==2){
		hem=.49+.16*k-y+.012*pleat;
		cloth=inside(hem,aa_y);
		fold*=1.-.49*inside(abs(hem+.05)-.009,aa_y);
	}else if(drape==3){
		cloth=.84;
		fold*=.85+.15*cos(y*18.+.4*pleat);
	}else if(drape==4){
		hem=y-.28-.37*k;
		cloth=inside(hem,aa_y);
		fold=.58+.24*cos(y*161.)*(1.-smoothstep(.004,.024,aa_y));
		dye=vec3(.53,.56,.47);
	}else if(drape>=5){
		hem=(drape==5 ? x : 1.-x)-(.26+.2*k+.09*cos(y*4.)+.014*pleat);
		cloth=inside(hem,aa);
	}
	float through=mix(.91+.09*textile,(.23+.72*textile)*fold,cloth);
	vec3 fabric=mix(vec3(1.),dye,cloth*.8);
	vec2 interior=p+sight*vec2(.036,.024);
	float objects=sill(interior,decor,aa,k);
	if(decor==4) glow+=.56*smoothstep(.57,.98,p.y);
	if(decor==2){
		vec2 bulb=(interior-vec2(k>.5 ? .755 : .245,.675))*vec2(6.7,9.);
		glow=.36*glow+3.1/(1.+dot(bulb,bulb));
	}
	if(tv_house && drape!=0){
		float trim_y=.118+.021*cos(x*31.);
		float net=inside(abs(y-trim_y)-.019,aa_y);
		through*=1.-net*(.34+.23*sin(x*136.));
	}
	float turn = smoothstep(0.07*k,0.68+0.27*k,dread);
	float shadow = 0.0;
	if (resident != 0 && turn < 1.0) {
		float phase = TIME*(resident==1 ? 0.48 : 0.39)+k*6.28;
		float shift = television ? 0.21+0.06*sin(phase) : 0.68*sin(phase);
		vec2 local = (p-0.5)*pane_metres + sight*0.068;
		// Window centre 1.32 m above the room floor.
		vec2 uv = vec2(resident==1 ? 0.25 : 0.75,0.34) + (local-vec2(shift,0.0))*vec2(0.25,0.5);
		float mask = texture(shadows_atlas,uv).a;
		mask *= 1.0-smoothstep(0.55,0.75,abs(local.x-shift));
		shadow = mask*mix(0.94,0.77,cloth);
	}
	// The dark figure stops at the curtain. Sample the front of the head
	// independently of the shoulders so it inclines towards a passing viewer.
	vec3 room = COLOR.rgb*2.;
	if (turn > 0.0) {
		float beat = TIME*0.79+k*17.0;
		float pause = smoothstep(0.87,1.0,sin(beat));
		float variant = fract(k*17.82);
		float side = variant > 0.5 ? 1.0 : -1.0;
		float shift = side*(.158+.067*fract(k*6.37))+.082*gaze;
		vec2 q = p-vec2(0.5+shift,0.255+0.155*(variant-0.5)-0.07*rise);
		float neck = smoothstep(0.095,0.32,q.y);
		float cant = side*(0.085+0.17*k+pause*0.13);
		q.x -= gaze*(0.063-0.14*neck)+q.y*cant+0.012*sin(beat);
		q.y += cant*q.x*(1.0-neck);
		q.x += (0.012+pause*0.065)*sin(q.y*9.0+beat)*neck;
		q.x *= mix(0.64,0.79+0.12*k,neck);
		q.y *= 0.59+0.27*variant;
		vec2 atlas = vec2(variant>0.5 ? 0.25 : 0.75,0.24)+q*vec2(0.25,0.5);
		vec4 body = texture(shadows_atlas,atlas);
		float face = dot(body.rgb,weights)*(1.0-neck);
		shadow = mix(shadow,body.a*(0.988-0.20*face),turn);
		room = mix(room,mix(vec3(0.72,0.53,0.31),vec3(0.55,0.68,0.59),k),turn);
		glow = mix(glow,1.35-0.67*length(p-vec2(0.5,0.32)),turn);
		through = mix(through,0.75+0.24*textile-.19*cloth*fold,turn);
	}
	if(tv_house){
		glow*=mix(1.,film.x,bounce*turn);
		room*=mix(vec3(1.),vec3(.42,.72,1.3),turn*.73);
	}
	through *= 1.0-shadow;
	through *= clamp(0.93+relief*1.35,0.52,1.22);
	through *= mix(0.68,1.06,k);
	float rim = min(edge,min(p.y,1.0-p.y));
	through *= 0.55+0.45*smoothstep(0.0,0.13,rim);
	// The upright at x=.5 is part of both house meshes.
	float bar=1.;
	if(frame_id==1) bar=abs(p.y-.34);
	if(frame_id==2) bar=min(abs(p.y-.33),abs(p.y-.665));
	if(frame_id==3) bar=abs(p.y-(p.x<.5 ? .31 : .56));
	if(frame_id==4) bar=abs(p.y-.175);
	if(frame_id==5 && p.x>.5) bar=abs(p.y-.29);
	float sash=max(inside(bar-.016/pane_metres.y,aa_y),inside(rim-.015,aa));
	through*=mix(1.,.026,sash);
	through*=1.-objects*.965;
	room*=mix(fabric,vec3(1.),turn*.58);
	ALBEDO = vec3(0.05,0.042,0.033);
	ROUGHNESS = clamp(0.26-relief*0.68,0.09,0.46);
	// The lamp and sky break into pinpoints along each bead's edge.
	vec2 slope = vec2(dFdx(relief),dFdy(relief));
	NORMAL = normalize(NORMAL-vec3(slope,0.0)*0.63);
	vec3 light=room*glow*through;
	if(television){
		vec4 set_color=receiver(p,sight,aa);
		float front=set_color.a*(1.-.86*cloth)*(1.-sash)*(1.-shadow)*smoothstep(.0,.06,rim);
		light=mix(light,set_color.rgb,front*(1.-.76*turn));
	}
	EMISSION=light;
}
