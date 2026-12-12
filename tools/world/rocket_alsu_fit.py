"""Tailor Alsu's two layered outfits in the original Y-up bind space."""
import numpy as np
from scipy.interpolate import PchipInterpolator


# Each station gives the pattern height in mm, then the changes in side
# width, front depth and back depth as fractions of the original radii.
# The wool-lined jacket has extra ease over the summer top at the belt.
_JACKET = [
    (520, 0, 0, 0), (680, -.035, -.022, -.010),
    (790, -.012, -.018, .013), (875, .006, -.028, .038),
    (930, .002, -.117, .024), (994, -.038, -.115, -.015),
    (1055, -.083, -.113, -.050), (1100, -.098, -.116, -.071),
    (1140, -.085, -.105, -.075), (1200, -.038, -.055, -.041),
    (1250, 0, .018, -.008), (1280, 0, .024, 0), (1345, 0, 0, 0),
]
_SUMMER = [
    (520, 0, 0, 0), (680, -.035, -.022, -.010),
    (790, -.012, -.018, .013), (875, .006, -.018, .038),
    (930, .002, -.035, .023), (994, -.018, -.060, -.022),
    (1055, -.068, -.092, -.073), (1100, -.085, -.102, -.084),
    (1140, -.072, -.098, -.073), (1200, -.029, -.048, -.031),
    (1250, 0, .022, -.005), (1280, 0, .029, 0), (1345, 0, 0, 0),
]


def _ease(value):
    t = np.clip(value, 0., 1.)
    return t*t*(3.-2.*t)


def fit(role, xyz, tri, data):
    """Fit the cloth and its underlayers together to keep coincident seams closed."""
    if role not in ("Alsu", "AlsuSummer"):
        return
    stations = np.asarray(_JACKET if role == "Alsu" else _SUMMER)
    section = PchipInterpolator(stations[:, 0], stations[:, 1:])
    x, y, _ = xyz.T
    chosen = (y > .520) & (y < 1.345) & (np.abs(x) < .205)
    bind = xyz[chosen]

    def tailor(points):
        x, y, z = points.T
        side, front, back = section(y*1000.).T
        # The armholes meet the side panels at x=±135 mm near the shoulder.
        # Let the darts run out before the spread sleeves begin.
        edge = .205 - .071*_ease((y-1.19)/.08)
        taper = _ease((edge-np.abs(x))/.032)
        distance = z+.018
        depth = back + (front-back)*_ease((distance+.038)/.076)
        return np.column_stack((x*(1.+side*taper), y, z+distance*depth*taper))

    # Transport the authored split normals through the same smooth map.
    delta = 1.e-5
    gradient = np.stack([(tailor(bind+axis)-tailor(bind-axis))/(2*delta)
                         for axis in np.eye(3)*delta], axis=1)
    normal = np.linalg.solve(gradient, data["NORMAL"][chosen, :, None])[..., 0]
    data["NORMAL"][chosen] = normal/np.maximum(np.linalg.norm(normal, axis=1, keepdims=True), 1.e-10)
    xyz[chosen] = tailor(bind)
