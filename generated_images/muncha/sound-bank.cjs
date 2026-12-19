// Rebuild the offline browser audio bank from the game's credited WAVs.
const fs=require('node:fs'),path=require('node:path');
const sources={
 room:'banya/banya_room_loop', drip:'banya/drip_loop',steam:'banya/steam_burst',water:'banya/water_scoop',
 wood:'foley/wood_tap',door:'foley/door_creak',clank:'foley/metal_rattle',board:'foley/hollow_board',
 step:'bath_spirit/spirit_wet_step',breath:'bath_spirit/spirit_exhale',creak:'bath_spirit/spirit_creak',
 boot:'footsteps/step_wood_01',tea:'village_life/tea',tune:'sound_mood/tv_static',dog:'sound_mood/dog_distant',
 click:'foley/keyboard_key',fire:'sound_mood/stove_kindling',branch:'sound_mood/forest_branch'
};
const bank={};
for(const [id,p] of Object.entries(sources)){
  bank[id]=fs.readFileSync(path.join(__dirname,'../../game/assets/audio/act1',p+'.wav')).toString('base64');
}
fs.writeFileSync(path.join(__dirname,'sounds.js'),'const samples='+JSON.stringify(bank)+';\n');
