"""Rebuild Alsu's six original print layouts (offline, fontTools).

Use the OFL typefaces included with the game. The two names are set as
typography, without tracing official logos or reproducing catalogue art.
"""
from functools import lru_cache
from pathlib import Path
from math import sin, cos, radians

from fontTools.ttLib import TTFont
from fontTools.pens.svgPathPen import SVGPathPen
from fontTools.pens.transformPen import TransformPen

GAME = Path(__file__).resolve().parents[2] / "game"
OUT = GAME / "assets/third_party/rocketbox/alsu_prints.svg"
NARROW = "PT_Sans-Narrow-Web-Bold"
BOLD = "PT_Sans-Web-Bold"
SERIF = "CormorantGaramond-Italic-Variable"
IVORY, SILVER, INK, BERRY, GOLD = "#fff1d2", "#dbecf6", "#371738", "#991c33", "#e7ae54"


@lru_cache(None)
def font(name):
    f = TTFont(GAME / "assets/fonts" / (name+".ttf"))
    return f.getGlyphSet(location={"wght":700} if "Variable" in name else None), f.getBestCmap()


def letters(word, y, width, height, color, name=BOLD, arch=0, spacing=0):
    glyphs, cmap = font(name)
    chars = [glyphs[cmap[ord(c)]] for c in word]
    scale = width/(sum(g.width for g in chars)+spacing*(len(chars)-1))
    pen = SVGPathPen(glyphs, ntos=lambda n: str(round(n,1)))
    start = 256-width/2
    for glyph in chars:
        center = start + glyph.width*scale*.5
        a = (center-256)/(width*.5)
        offset = y + arch*a*a
        glyph.draw(TransformPen(pen,(scale, 4*arch*a*scale/width, 0,
                                    -height/700, start,offset-2*arch*a*scale*glyph.width/width)))
        start += (glyph.width+spacing)*scale
    return '<path fill="'+color+'" d="'+pen.getCommands()+'"/>'


def path(d, color, stroke=0):
    return '<path d="'+d+'" '+('fill="none" stroke="'+color+'" stroke-width="'+str(stroke)+'"' if stroke
            else 'fill="'+color+'"')+'/>'


def star(x,y,r,color):
    return (f'<g transform="translate({x} {y}) scale({r/20})">'+
            path("M0 -27Q2 -2 19 0Q2 2 0 27Q-2 2 -19 0Q-2 -2 0 -27Z",color)+'</g>')


def pair(motif):
    return motif+'<g transform="translate(512 0) scale(-1 1)">'+motif+'</g>'


def moth():
    wing = path("M255 208C225 128 107 116 48 69Q47 141 85 168Q42 200 142 218C75 249 127 324 192 286L119 363Q200 327 241 242Z",SILVER,7)
    wing += path("M253 204Q197 135 81 110Q105 173 190 190Q157 154 123 143Q201 155 253 204M238 229Q149 211 135 259Q172 303 238 229",SILVER)
    wing += path("M232 208Q118 182 92 193Q134 219 232 208M243 241Q216 300 154 332",SILVER,4)
    wing += path("M255 190Q237 123 195 119",IVORY,4)+star(184,250,17,INK)
    wing += star(111,304,13,IVORY)+star(72,269,8,IVORY)
    return pair(wing)+star(256,209,46,IVORY)+star(256,95,17,SILVER)+letters("Your Yool",429,350,75,SILVER,SERIF)


def sun():
    d='<g transform="translate(12 -69) scale(.96)">'
    d+='<circle cx="256" cy="266" r="85" fill="#ee5b34"/>'
    for i in range(17):
        a=radians(i*11.25)
        l=134 if i%2 else 115
        d+=path("M%.1f %.1fL%.1f %.1f"%(256-99*cos(a),266-99*sin(a),256-l*cos(a),266-l*sin(a)),BERRY,5)
    d+=path("M49 270Q145 210 237 267T463 237V290L403 328L295 356H166L60 304Z",IVORY)
    for i in range(6):
        x,y=54+18*i,267+25*i
        d+=path(f"M{x} {y}Q156 {y-46} 256 {y}T{512-x} {y}",BERRY,16-i)
    return d+'</g>'+letters("RAKHIM",432,322,83,BERRY,NARROW,-13,28)


def swans():
    d=path("M253 179C243 114 154 136 193 206Q224 266 208 286Q182 318 71 251C96 372 243 372 236 282C232 242 183 197 207 171Q228 155 253 179Z",INK)
    d+=path("M254 173C223 75 118 130 158 215Q183 276 157 270Q121 267 78 231M75 309Q94 383 219 364",INK,6)
    d+=star(133,144,14,INK)+star(116,188,7,INK)
    return pair(d)+star(256,249,21,"#a43356")+star(256,107,17,INK)+letters("YOUR YOOL",432,325,42,INK,NARROW,0,135)


def varsity():
    d='<g transform="translate(19 -103) scale(.93)">'
    bud=path("M256 284Q189 277 199 212Q236 225 256 277M251 322Q215 283 152 310Q169 338 251 322M250 354Q145 369 117 244Q112 334 195 365Q227 375 250 354",GOLD)
    bud+=path("M204 331Q115 305 116 225M148 309Q97 284 81 257M172 330Q119 329 94 310M196 350Q165 355 128 344",IVORY,6)
    return d+pair(bud)+path("M256 183Q225 221 256 255Q287 221 256 183M252 271V365H260V271Z",GOLD)+star(256,400,16,IVORY)+'</g>'+letters("RAKHIM",409,370,88,IVORY,BOLD,23,21)


def reflection():
    d='<g transform="translate(0 -126)">'
    for i in range(5):
        d+=f'<ellipse cx="256" cy="{298+i*9}" rx="{53+i*35}" ry="{9+i*15}" stroke="{SILVER}" fill="none" stroke-width="{6-i*.65}"/>'
    d+=path("M256 207C227 256 217 287 256 292C295 287 285 256 256 207Z","#8ae4e0")
    return d+star(372,231,20,IVORY)+star(102,219,11,IVORY)+star(256,425,13,SILVER)+'</g>'+letters("Your Yool",412,360,104,IVORY,SERIF)


def racing():
    d='<g transform="translate(50 0) skewX(-11)">'+letters("RAKHIM",310,430,119,BERRY,NARROW,0,0)+'</g>'
    d+=path("M34 134H257L204 175H34ZM254 328H478V365H199Z",BERRY)
    for i in range(4):
        for j in range(2):
            x=268+43*i+21*j
            d+=path(f"M{x} {134+21*j}h21v21h-21Z","#202348")
    return d+star(147,362,31,"#202348")+star(92,362,15,"#202348")


if __name__ == "__main__":
    with OUT.open("w") as out:
        print('<svg xmlns="http://www.w3.org/2000/svg" width="1536" height="1024" viewBox="0 0 1536 1024">',file=out)
        for i, graphic in enumerate((moth,sun,swans,varsity,reflection,racing)):
            print(f'<g transform="translate({512*(i%3)} {512*(i//3)})" stroke-linecap="round" stroke-linejoin="round">',
                  graphic(),'</g>',file=out)
        print('</svg>',file=out)
