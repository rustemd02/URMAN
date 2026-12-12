"""Secondary UVs for the resident portraits, on the deforming skin only.

Coordinates below are neutral-pose landmarks. The eyes, inner lips, lashes
and silhouette stay on the original UV chart throughout a blink or viseme.
"""
import numpy as np

# Mesh (half eye spacing, eye, nose base, lips, chin, skin's forward depth)
# in mm and corresponding reference landmarks in pixels, top left origin.
FIT = {
    "Alsu": ((31,1613,1568,1549,1511,76), (655,161,531,791,891,1082)),
    "Mansur": ((33,1686,1637,1613,1568,148), (323,85,867,986,1051,1175)),
    "Gulsina": ((31,1613,1564,1545,1506,78), (951,83,236,346,408,524)),
    "TimurHazrat": ((33,1686,1637,1615,1568,151), (641,161,496,724,843,1122)),
    "Rinat": ((33,1686,1641,1615,1570,149), (954,77,895,1004,1067,1183)),
    "Kid1": ((26,1331,1292,1274,1240,119), (324,73,294,383,441,545)),
    "Kid2": ((25,1326,1290,1273,1236,65), (948,71,294,388,443,543)),
    "Kid3": ((26,1331,1292,1274,1240,119), (331,74,916,1015,1077,1186)),
}


def fade(x):
    x = np.clip(x, 0., 1.)
    return x*x*(3-2*x)


def register(role, xyz, regions, data):
    if role=="AlsuSummer":
        role="Alsu"
    if role not in FIT:
        return
    (dx, eye, nose, mouth, chin, depth), (cx, rx, ey, ny, my, cy) = FIT[role]
    x,y,z = (xyz*1000).T
    skin = regions == regions[z.argmax()]
    horizontal = x*rx/dx
    vertical = np.interp(y, [chin, mouth, nose, eye, eye+80], [cy,my,ny,ey,ey-80*rx/dx])
    if role=="Alsu":
        # The corners of the reference smile sit higher than the closed lip.
        vertical -= 24*fade(abs(x)/25)*np.exp(-((y-mouth)/12)**2)
        horizontal += 9*np.exp(-((y-mouth)/39)**2)
    # Fade across the temples and beneath the chin, before projecting onto
    # the ears or neck. Preserve the anatomical aperture on both eyelids.
    mix = skin*fade((z-depth+79)/42)*fade((y-chin)/21)*fade((eye+62-y)/30)
    mix *= fade((2.26*dx-abs(x))/(dx*.58))
    socket = np.hypot((abs(x)-dx)/(.53*dx),(y-eye)/(.235*dx))
    mix *= fade((socket-.65)/.59)
    if role=="TimurHazrat":
        mix = skin*fade((z-depth+99)/46)*fade((y-chin+7)/18)*fade((eye+66-y)/31)
        mix *= fade((2.35*dx-abs(x))/(dx*.58))*fade((socket-.62)/.51)
    if role=="Alsu":
        # Pick up the kohl and smoky shadow above the moving lid. Sample
        # only the surrounding skin outside the eyeball, including blinks.
        upper = fade((y-eye+3)/6)
        mix = np.maximum(mix,skin*upper*fade((z-19)/16)*fade((abs(x)-12)/6)
                         *fade((59-abs(x))/10)*fade((eye+24-y)/12))
    eyes = np.zeros_like(y)
    for i, count in enumerate(np.bincount(regions)):
        if count==73 and abs((y[regions==i]).mean()-eye)<3:
            eyes[regions==i]=1.
    data["TEXCOORD_1"] = np.clip(np.column_stack([cx+horizontal,vertical])/1254, 0., 1.)
    data["COLOR_0"] = np.column_stack([mix,eyes,np.ones_like(mix)])
