# Character texture variants

## mansur_age_v1_albedo.png

- Purpose: an age-color variant for Mansur's head only; the shared male atlas and eye/normal textures remain unchanged.
- Source: `game/assets/generated/urman_character_kit_T_Superhero_Male_Dark.png`, derived from Quaternius Universal Base Characters Standard (CC0). Upstream provenance is recorded in `assets/source/blender/characters/README.md`.
- Tool: built-in ImageGen, 2026-09-12, precise-object-edit. Generated source is 1254 × 1254; normalized to 1024 × 1024 with the existing `sips -z 1024 1024` workflow. UVs use normalized coordinates.
- Generated-source SHA-256: `65e0af3c3237daf5d83ecde8ed5817f2d9dd06d1bdb86c13004098d7cb733b19`.
- Runtime SHA-256: `1a650889ed159b6cc39ca9dd5f9f24b595d61916aa8893e05d9bc53d74668608`.
- Status: native face/UV review passed in `mansur_age_v1_frames` (close view and full room). Other character face maps remain unchanged. Color wrinkles do not replace age geometry; overall character art lock remains open.

Prompt:

> Use case: precise-object-edit. Asset type: 1024x1024 RGB UV texture atlas for a stylized 3D game character, original CC0 Quaternius male albedo. Edit target: attached UV atlas. Change ONLY the facial skin island in the upper-left area (roughly x0..390 y35..365). Make this same face read as a kindly weathered man about 70 years old: subtle forehead creases, eye corner wrinkles, soft under-eye folds, nasolabial folds, slightly less saturated cheeks. Hand-painted stylized game albedo, broad soft shapes compatible with Zelda BOTW/TOTK-inspired rendering, no photoreal pores or deep black lines. CRITICAL: preserve exact 1024x1024 canvas, every UV island boundary, eye socket positions, nose and mouth position, facial proportions, colors outside the face region, and all other atlas content. Do not draw eyeballs (separate material), hair or beard. No repacking, no portrait, no crop, no labels, no lighting effects. Return the entire edited atlas in the exact original layout.

The corresponding female-atlas generation was rejected by the image tool's safety filter; no female variant was produced or included.

## urman_skin_detail.png

Generated with the built-in ImageGen tool on 2026-12-12. The four swatches provide fine colour and roughness variation in `GeneratedCharacterKitDressing.Complexion`. The base maps use MakeHuman UVs. Skin, lashes, brows and the mouth follow the animated head. No projected faces are used.

### Generation prompt

> Use case: game-asset. Make one square texture sheet for the microdetail pass on physically based 3D skin. Exactly FOUR edge-to-edge rectangular patches arranged in a precise 2x2 square grid. Each is a seamless, tileable, flat skin MATERIAL detail texture. No people, no faces, no body parts, no outlines, no type, no template, no frame, no seams, no gutter. Straight-on orthographic scanner, zero perspective, single even neutral cross-polarized light, perfectly diffuse colour with no reflections, no highlights, no directional shadows. True to life subtly warm tan peach complexion common to all squares. Surface texture covers all edges. Think each quadrant is a close-up scan covering about 8cm by 8cm of skin. Fine high-frequency variation, unretouched tiny pores, capillaries.
> Top left: youthful complexion with sparse delicate small natural cinnamon freckles, subtle and elegant, fine pores and peach fuzz near invisible. Top right: mature complexion with subtle cool dark stubble pores barely breaking the skin, subtle variation and human warmth, very faint short stubble dots, not hair. Bottom left: weathered, aged outdoor complexion with realistic fine lines, a few faint age spots and sun damage, deeper etched wrinkles mostly following horizontal arcs but no landmarks. Bottom right: soft, healthy, smooth peachy warm skin with extremely fine pores and very soft low-contrast subtle irregular blush mottling, no freckles here. The detail must look like real human skin material, no obvious pattern, no repeated stamps. Not a picture of a person. Perfectly aligned 2x2 seamless PBR albedo atlas for digital artists.

### Other portrait resources

The `mh_*.png` files are original CC0 textures from the [MakeHuman system assets](https://files2.makehumancommunity.org/asset_packs/makehuman_system_assets/makehuman_system_assets_cc0.zip). They include brownlight_eye, eyelashes01 and eyebrow001–004, 008 and 009. Geometry uses the corresponding OBJ and mhclo files, teeth_base and tongue01 in the same archive. The teeth and tongue sample colour at export time.

The HM08 head, age and expression targets, [default rig and skin weights](https://github.com/makehumancommunity/mpfb2/tree/3dd4b202ab5c2f1ac47e391d89302e0258ca3803/src/mpfb/data/rigs/standard) are from MakeHuman Community MPFB ([asset license](https://github.com/makehumancommunity/mpfb2/blob/3dd4b202ab5c2f1ac47e391d89302e0258ca3803/LICENSE.ASSETS.md)). The original clip skeleton is preserved. See `tools/world/village_people.py` for the rebuild command.
