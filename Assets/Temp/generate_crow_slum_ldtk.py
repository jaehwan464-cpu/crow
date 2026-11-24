import os
import json
import uuid
import numpy as np
from PIL import Image

OUT_LDTK = r"G:\project_crow\crow\Assets\LDtk\CROW_Slum.ldtk"
TILESET_PNG = r"G:\project_crow\crow\Assets\LDtk\Textures\Slum_Tileset.png"
os.makedirs(os.path.dirname(OUT_LDTK), exist_ok=True)


def make_uuid(seed_str):
    return str(uuid.uuid5(uuid.NAMESPACE_DNS, f"crow.ldtk.{seed_str}"))


def compute_opaque_bitstring():
    im = np.array(Image.open(TILESET_PNG).convert("RGBA"))
    bits = []
    for row in range(16):
        for col in range(16):
            cell = im[row * 64:(row + 1) * 64, col * 64:(col + 1) * 64, 3]
            bits.append("1" if np.all(cell > 240) else "0")
    return "".join(bits)


def tile_src(tid):
    return [(tid % 16) * 64, (tid // 16) * 64]


def tile_id(col, row):
    return row * 16 + col


# Exact tile IDs from build_ldtk_slum_assets.py
T_ROAD = [0, 1, 2, 3]
T_CURB_L, T_CURB_R = 4, 5
T_SAND_ROAD = [6, 7]
T_SUB = [16, 16, 16, 17, 16, 18, 16, 19]
T_CLIFF_L, T_CLIFF_R = 20, 21
T_STAIR_R_TOP, T_STAIR_R_BOT = 32, 33
T_STAIR_L_BOT, T_STAIR_L_TOP = 34, 35

T_DECK_L, T_DECK_M1, T_DECK_M2, T_DECK_R = 48, 49, 50, 51
T_GANTRY_L, T_GANTRY_M1, T_GANTRY_M2, T_GANTRY_R = 52, 53, 54, 55

T_WALL1, T_WALL2, T_DOOR, T_WINDOW, T_BUNKER, T_BOOTH = 64, 65, 66, 67, 68, 69
T_ROOF_L, T_ROOF_M, T_ROOF_R = 80, 81, 82
T_RAIL_L, T_RAIL_M, T_PILLAR, T_LADDER, T_FENCE_L, T_FENCE_R = 83, 84, 85, 86, 87, 88

T_BARRELS, T_CRATES, T_SAND_L, T_SAND_R = 96, 97, 98, 99
T_PIPE_L, T_PIPE_M, T_GEN_L, T_GEN_R, T_TRASH = 100, 101, 102, 103, 104
T_POLE_B, T_POLE_T = 105, 106

ICON_PLAYER, ICON_KNIFE, ICON_BATON, ICON_PISTOL, ICON_GATE, ICON_EXIT = 112, 113, 114, 115, 116, 117


def make_rule(uid, size, pattern, tile_ids, out_of_bounds=None, break_on_match=True):
    return {
        "uid": uid,
        "active": True,
        "size": size,
        "tileRectsIds": [[tid] for tid in tile_ids],
        "alpha": 1,
        "chance": 1,
        "breakOnMatch": break_on_match,
        "pattern": pattern,
        "flipX": False,
        "flipY": False,
        "xModulo": 1,
        "yModulo": 1,
        "xOffset": 0,
        "yOffset": 0,
        "tileXOffset": 0,
        "tileYOffset": 0,
        "tileRandomXMin": 0,
        "tileRandomXMax": 0,
        "tileRandomYMin": 0,
        "tileRandomYMax": 0,
        "checker": "None",
        "tileMode": "Single",
        "pivotX": 0,
        "pivotY": 0,
        "outOfBoundsValue": out_of_bounds,
        "invalidated": False,
        "perlinActive": False,
        "perlinSeed": uid * 131 + 17,
        "perlinScale": 0.2,
        "perlinOctaves": 2
    }


def make_defs():
    tileset_def = {
        "__cWid": 16,
        "__cHei": 16,
        "identifier": "Slum_Tileset",
        "uid": 2,
        "relPath": "Textures/Slum_Tileset.png",
        "embedAtlas": None,
        "pxWid": 1024,
        "pxHei": 1024,
        "tileGridSize": 64,
        "spacing": 0,
        "padding": 0,
        "tags": [],
        "tagsSourceEnumUid": None,
        "enumTags": [],
        "customData": [],
        "savedSelections": [],
        "cachedPixelData": {
            "opaqueTiles": compute_opaque_bitstring(),
            "averageColors": "0000" * 256
        }
    }

    def field_def(uid, ident, ftype, default_val=None):
        return {
            "identifier": ident,
            "doc": None,
            "__type": "Int" if ftype == "F_Int" else "String",
            "uid": uid,
            "type": ftype,
            "isArray": False,
            "canBeNull": False,
            "arrayMinLength": None,
            "arrayMaxLength": None,
            "editorDisplayMode": "ValueOnly",
            "editorDisplayScale": 1,
            "editorDisplayPos": "Above",
            "editorLinkStyle": "StraightArrow",
            "editorDisplayColor": None,
            "editorAlwaysShow": False,
            "editorShowInWorld": True,
            "editorCutLongValues": True,
            "editorTextSuffix": None,
            "editorTextPrefix": None,
            "useForSmartColor": False,
            "exportToToc": False,
            "searchable": True,
            "min": None,
            "max": None,
            "regex": None,
            "acceptFileTypes": None,
            "defaultOverride": None if default_val is None else {"id": "V_Int" if ftype == "F_Int" else "V_String", "params": [default_val]},
            "textLanguageMode": None,
            "symmetricalRef": False,
            "autoChainRef": False,
            "allowOutOfLevelRef": False,
            "allowedRefs": "OnlySame",
            "allowedRefsEntityUid": None,
            "allowedRefTags": [],
            "tilesetUid": None
        }

    def entity_def(uid, ident, col, tile_tid, w=64, h=96, fields=None):
        sx, sy = tile_src(tile_tid)
        return {
            "identifier": ident,
            "uid": uid,
            "tags": [],
            "exportToToc": False,
            "allowOutOfBounds": False,
            "doc": None,
            "width": w,
            "height": h,
            "resizableX": False,
            "resizableY": False,
            "minWidth": None,
            "maxWidth": None,
            "minHeight": None,
            "maxHeight": None,
            "keepAspectRatio": False,
            "tileOpacity": 1,
            "fillOpacity": 0.25,
            "lineOpacity": 1,
            "hollow": False,
            "color": col,
            "renderMode": "Tile",
            "showName": True,
            "tilesetId": 2,
            "tileRenderMode": "FitInside",
            "tileRect": {"tilesetUid": 2, "x": sx, "y": sy, "w": 64, "h": 64},
            "uiTileRect": None,
            "nineSliceBorders": [],
            "maxCount": 1 if ident == "PlayerSpawn" else 0,
            "limitScope": "PerLevel",
            "limitBehavior": "MoveLastOne",
            "pivotX": 0.5,
            "pivotY": 1.0,
            "fieldDefs": fields or []
        }

    entities_def = [
        entity_def(20, "PlayerSpawn", "#28D2F5", ICON_PLAYER, 64, 128),
        entity_def(21, "Enemy_Knife", "#DC4137", ICON_KNIFE, 64, 96, [field_def(210, "SectorIndex", "F_Int", 0)]),
        entity_def(22, "Enemy_Baton", "#55A55F", ICON_BATON, 64, 96, [field_def(220, "SectorIndex", "F_Int", 0)]),
        entity_def(23, "Enemy_Pistol", "#E1AF37", ICON_PISTOL, 64, 96, [field_def(230, "SectorIndex", "F_Int", 0)]),
        entity_def(24, "SectorGate", "#E66928", ICON_GATE, 64, 192, [field_def(240, "SectorIndex", "F_Int", 0)]),
        entity_def(25, "StageExit", "#A5EB5F", ICON_EXIT, 128, 192, [field_def(250, "NextScene", "F_String", "02_Slum_Late")]),
    ]

    def base_layer(uid, ltype, ident, tileset_uid=None):
        return {
            "__type": ltype,
            "identifier": ident,
            "type": ltype,
            "uid": uid,
            "doc": None,
            "uiColor": "#C49A6C",
            "gridSize": 64,
            "guideGridWid": 0,
            "guideGridHei": 0,
            "displayOpacity": 1,
            "inactiveOpacity": 1,
            "hideInList": False,
            "hideFieldsWhenInactive": True,
            "canSelectWhenInactive": True,
            "renderInWorldView": True,
            "pxOffsetX": 0,
            "pxOffsetY": 0,
            "parallaxFactorX": 0,
            "parallaxFactorY": 0,
            "parallaxScaling": True,
            "requiredTags": [],
            "excludedTags": [],
            "autoTilesKilledByOtherLayerUid": None,
            "uiFilterTags": [],
            "useAsyncRender": False,
            "intGridValues": [],
            "intGridValuesGroups": [],
            "autoRuleGroups": [],
            "autoSourceLayerDefUid": None,
            "tilesetDefUid": tileset_uid,
            "tilePivotX": 0,
            "tilePivotY": 0,
            "biomeFieldUid": None
        }

    l_entities = base_layer(10, "Entities", "Entities", None)
    l_props = base_layer(11, "Tiles", "Foreground_Props", 2)

    l_oneway = base_layer(12, "IntGrid", "OneWay_Platforms", 2)
    l_oneway["intGridValues"] = [
        {"value": 1, "identifier": "ConcreteDeck", "color": "#C8A464", "tile": {"tilesetUid": 2, "x": 64, "y": 192, "w": 64, "h": 64}, "groupUid": 0},
        {"value": 2, "identifier": "SteelGantry", "color": "#7B8794", "tile": {"tilesetUid": 2, "x": 320, "y": 192, "w": 64, "h": 64}, "groupUid": 0},
    ]
    l_oneway["autoRuleGroups"] = [{
        "uid": 300,
        "name": "Platforms",
        "color": None,
        "icon": None,
        "active": True,
        "isOptional": False,
        "rules": [
            make_rule(301, 3, [0, 0, 0, -1, 1, 1, 0, 0, 0], [T_DECK_L], out_of_bounds=0),
            make_rule(302, 3, [0, 0, 0, 1, 1, -1, 0, 0, 0], [T_DECK_R], out_of_bounds=0),
            make_rule(303, 1, [1], [T_DECK_M1, T_DECK_M2]),
            make_rule(304, 3, [0, 0, 0, -2, 2, 2, 0, 0, 0], [T_GANTRY_L], out_of_bounds=0),
            make_rule(305, 3, [0, 0, 0, 2, 2, -2, 0, 0, 0], [T_GANTRY_R], out_of_bounds=0),
            make_rule(306, 1, [2], [T_GANTRY_M1, T_GANTRY_M2]),
        ],
        "usesWizard": False,
        "requiredBiomeValues": [],
        "biomeRequirementMode": 0
    }]

    l_ground = base_layer(13, "IntGrid", "Ground", 2)
    l_ground["intGridValues"] = [
        {"value": 1, "identifier": "AsphaltGround", "color": "#735846", "tile": {"tilesetUid": 2, "x": 0, "y": 0, "w": 64, "h": 64}, "groupUid": 0},
        {"value": 2, "identifier": "StairRightUp", "color": "#9B8B7A", "tile": {"tilesetUid": 2, "x": 0, "y": 128, "w": 64, "h": 64}, "groupUid": 0},
        {"value": 3, "identifier": "StairLeftUp", "color": "#8E7E6E", "tile": {"tilesetUid": 2, "x": 128, "y": 128, "w": 64, "h": 64}, "groupUid": 0},
        {"value": 4, "identifier": "SandShoulder", "color": "#C49A5E", "tile": {"tilesetUid": 2, "x": 384, "y": 0, "w": 64, "h": 64}, "groupUid": 0},
    ]
    l_ground["autoRuleGroups"] = [{
        "uid": 400,
        "name": "SlumTerrain",
        "color": None,
        "icon": None,
        "active": True,
        "isOptional": False,
        "rules": [
            make_rule(401, 3, [0, -1, 0, -1, 1, 1, 0, 1, 0], [T_CURB_L], out_of_bounds=1),
            make_rule(402, 3, [0, -1, 0, 1, 1, -1, 0, 1, 0], [T_CURB_R], out_of_bounds=1),
            make_rule(403, 3, [0, -1, 0, 0, 1, 0, 0, 0, 0], T_ROAD, out_of_bounds=1),
            make_rule(404, 3, [0, -4, 0, 0, 4, 0, 0, 0, 0], T_SAND_ROAD, out_of_bounds=4),
            make_rule(405, 1, [2], [T_STAIR_R_BOT]),
            make_rule(406, 1, [3], [T_STAIR_L_BOT]),
            make_rule(407, 1, [1], T_SUB),
            make_rule(408, 1, [4], T_SUB),
        ],
        "usesWizard": False,
        "requiredBiomeValues": [],
        "biomeRequirementMode": 0
    }]

    l_bg = base_layer(14, "Tiles", "Buildings_BG", 2)

    return {
        "layers": [l_entities, l_props, l_oneway, l_ground, l_bg],
        "entities": entities_def,
        "tilesets": [tileset_def],
        "enums": [],
        "externalEnums": [],
        "levelFields": []
    }


class SlumLevelBuilder:
    def __init__(self, ident, uid, c_wid=260, c_hei=22, world_y=0):
        self.ident = ident
        self.uid = uid
        self.c_wid = c_wid
        self.c_hei = c_hei
        self.world_y = world_y
        self.ground = np.zeros((c_hei, c_wid), dtype=np.int32)
        self.oneway = np.zeros((c_hei, c_wid), dtype=np.int32)
        self.bg_tiles = []
        self.prop_tiles = []
        self.entities = []

    def fill_ground(self, x0, x1, top_cy, val=1):
        for cx in range(max(0, x0), min(self.c_wid, x1)):
            for cy in range(max(0, top_cy), self.c_hei):
                self.ground[cy, cx] = val

    def add_stair_ramp(self, cx, bot_cy, right_up=True):
        # Single walkable stair block rising by 1m cleanly
        self.ground[bot_cy, cx] = 2 if right_up else 3

    def add_oneway(self, x0, x1, cy, kind=1):
        for cx in range(max(0, x0), min(self.c_wid, x1)):
            self.oneway[cy, cx] = kind

    def put_bg(self, cx, cy, tid, flip_x=False):
        if 0 <= cx < self.c_wid and 0 <= cy < self.c_hei:
            self.bg_tiles.append({
                "px": [cx * 64, cy * 64],
                "src": tile_src(tid),
                "f": 1 if flip_x else 0,
                "t": tid,
                "d": [cy * self.c_wid + cx],
                "a": 1
            })

    def put_prop(self, cx, cy, tid, flip_x=False):
        if 0 <= cx < self.c_wid and 0 <= cy < self.c_hei:
            self.prop_tiles.append({
                "px": [cx * 64, cy * 64],
                "src": tile_src(tid),
                "f": 1 if flip_x else 0,
                "t": tid,
                "d": [cy * self.c_wid + cx],
                "a": 1
            })

    def build_shack(self, x0, width, ground_top_cy, stories=1, has_ladder=True, has_door=True, has_railing=False):
        """Construct cohesive front-facing corrugated metal slum building grounded flush on ground_top_cy."""
        h = 2 if stories == 1 else 4
        for s in range(stories):
            base_cy = ground_top_cy - s * 2
            # Walls (2 tiles tall)
            for cx in range(x0, x0 + width):
                rel = cx - x0
                if s == 0 and has_door and rel == width // 2:
                    self.put_bg(cx, base_cy - 1, T_DOOR)
                    self.put_bg(cx, base_cy - 2, T_WALL1)
                elif rel == 1 or rel == width - 2:
                    self.put_bg(cx, base_cy - 1, T_WALL2)
                    self.put_bg(cx, base_cy - 2, T_WINDOW)
                else:
                    wt = T_WALL1 if (cx + s) % 2 == 0 else T_WALL2
                    self.put_bg(cx, base_cy - 1, wt)
                    self.put_bg(cx, base_cy - 2, T_WALL2 if wt == T_WALL1 else T_WALL1)
        roof_cy = ground_top_cy - h - 1
        for cx in range(x0, x0 + width):
            if cx == x0:
                self.put_bg(cx, roof_cy, T_ROOF_L)
            elif cx == x0 + width - 1:
                self.put_bg(cx, roof_cy, T_ROOF_R)
            else:
                self.put_bg(cx, roof_cy, T_ROOF_M)
        if has_ladder:
            lx = x0 + width - 1
            for cy in range(ground_top_cy - h, ground_top_cy):
                self.put_bg(lx, cy, T_LADDER)
        if has_railing:
            for cx in range(x0, x0 + width):
                self.put_bg(cx, roof_cy - 1, T_RAIL_L if cx == x0 else T_RAIL_M)

    def build_supported_deck(self, x0, x1, deck_cy, ground_top_cy, kind=1, has_rail=True, has_ladder=True):
        """Place OneWay platform + real structural support pillars reaching down to ground_top_cy!"""
        self.add_oneway(x0, x1, deck_cy, kind=kind)
        # Visual pillars at ends + every 6m down to terrain
        pillar_cols = list(range(x0, x1 - 1, 6))
        if (x1 - 1) not in pillar_cols:
            pillar_cols.append(x1 - 1)
        for px in pillar_cols:
            for cy in range(deck_cy, ground_top_cy):
                self.put_bg(px, cy, T_PILLAR)
        if has_rail:
            for cx in range(x0, x1):
                self.put_bg(cx, deck_cy - 1, T_RAIL_L if cx == x0 else T_RAIL_M)
        if has_ladder and (x1 - x0) >= 4:
            lx = x1 - 2
            for cy in range(deck_cy, ground_top_cy):
                self.put_bg(lx, cy, T_LADDER)

    def build_fence(self, x0, x1, ground_top_cy):
        for cx in range(x0, x1):
            self.put_bg(cx, ground_top_cy - 1, T_FENCE_L if (cx - x0) % 2 == 0 else T_FENCE_R)

    def build_pipe(self, x0, x1, ground_top_cy):
        for cx in range(x0, x1):
            self.put_prop(cx, ground_top_cy - 1, T_PIPE_L if cx == x0 else T_PIPE_M)

    def build_outer_wall(self, x0, x1, ground_top_cy, height_tiles=5):
        for cx in range(x0, x1):
            for dy in range(1, height_tiles + 1):
                self.put_bg(cx, ground_top_cy - dy, T_BUNKER)

    def build_pole(self, cx, ground_top_cy):
        self.put_bg(cx, ground_top_cy - 1, T_POLE_B)
        self.put_bg(cx, ground_top_cy - 2, T_POLE_B)
        self.put_bg(cx, ground_top_cy - 3, T_POLE_T)

    def add_entity(self, ident, def_uid, cx, cy, tid, color, w=64, h=96, fields=None):
        self.entities.append({
            "__identifier": ident,
            "__grid": [cx, cy],
            "__pivot": [0.5, 1],
            "__tags": [],
            "__tile": {"tilesetUid": 2, "x": tile_src(tid)[0], "y": tile_src(tid)[1], "w": 64, "h": 64},
            "__smartColor": color,
            "iid": make_uuid(f"{self.ident}.{ident}.{cx}.{cy}.{len(self.entities)}"),
            "width": w,
            "height": h,
            "defUid": def_uid,
            "px": [cx * 64 + 32, cy * 64],
            "fieldInstances": fields or [],
            "__worldX": cx * 64 + 32,
            "__worldY": cy * 64 + self.world_y
        })

    def add_enemy(self, kind, cx, ground_cy, sector_idx):
        cfg = {
            "Enemy_Knife": (21, ICON_KNIFE, "#DC4137", 210),
            "Enemy_Baton": (22, ICON_BATON, "#55A55F", 220),
            "Enemy_Pistol": (23, ICON_PISTOL, "#E1AF37", 230),
        }[kind]
        self.add_entity(kind, cfg[0], cx, ground_cy, cfg[1], cfg[2], 64, 96, [
            {"__identifier": "SectorIndex", "__type": "Int", "__value": sector_idx, "__tile": None, "defUid": cfg[3],
             "realEditorValues": [{"id": "V_Int", "params": [sector_idx]}]}
        ])

    def add_gate(self, cx, ground_cy, sector_idx):
        self.add_entity("SectorGate", 24, cx, ground_cy, ICON_GATE, "#E66928", 64, 192, [
            {"__identifier": "SectorIndex", "__type": "Int", "__value": sector_idx, "__tile": None, "defUid": 240,
             "realEditorValues": [{"id": "V_Int", "params": [sector_idx]}]}
        ])

    def add_exit(self, cx, ground_cy, next_scene):
        self.add_entity("StageExit", 25, cx, ground_cy, ICON_EXIT, "#A5EB5F", 128, 192, [
            {"__identifier": "NextScene", "__type": "String", "__value": next_scene, "__tile": None, "defUid": 250,
             "realEditorValues": [{"id": "V_String", "params": [next_scene]}]}
        ])

    def evaluate_ground_auto_tiles(self):
        tiles = []
        for cy in range(self.c_hei):
            for cx in range(self.c_wid):
                v = self.ground[cy, cx]
                if v == 0:
                    continue
                up = self.ground[cy - 1, cx] if cy > 0 else 0
                left = self.ground[cy, cx - 1] if cx > 0 else v
                right = self.ground[cy, cx + 1] if cx < self.c_wid - 1 else v
                if v == 2:
                    tid, rule_uid = T_STAIR_R_BOT, 405
                elif v == 3:
                    tid, rule_uid = T_STAIR_L_BOT, 406
                elif up == 0 and v == 4:
                    tid, rule_uid = T_SAND_ROAD[(cx * 7 + cy) % len(T_SAND_ROAD)], 404
                elif up == 0 and left == 0:
                    tid, rule_uid = T_CURB_L, 401
                elif up == 0 and right == 0:
                    tid, rule_uid = T_CURB_R, 402
                elif up == 0:
                    tid, rule_uid = T_ROAD[(cx * 3 + cy) % len(T_ROAD)], 403
                elif left == 0:
                    tid, rule_uid = T_CLIFF_L, 407
                elif right == 0:
                    tid, rule_uid = T_CLIFF_R, 407
                else:
                    tid, rule_uid = T_SUB[(cx * 17 + cy * 31) % len(T_SUB)], 407
                tiles.append({
                    "px": [cx * 64, cy * 64],
                    "src": tile_src(tid),
                    "f": 0,
                    "t": tid,
                    "d": [rule_uid, cy * self.c_wid + cx],
                    "a": 1
                })
        return tiles

    def evaluate_oneway_auto_tiles(self):
        tiles = []
        for cy in range(self.c_hei):
            for cx in range(self.c_wid):
                v = self.oneway[cy, cx]
                if v == 0:
                    continue
                left = self.oneway[cy, cx - 1] if cx > 0 else 0
                right = self.oneway[cy, cx + 1] if cx < self.c_wid - 1 else 0
                if v == 1:
                    if left != 1:
                        tid, rule_uid = T_DECK_L, 301
                    elif right != 1:
                        tid, rule_uid = T_DECK_R, 302
                    else:
                        tid, rule_uid = (T_DECK_M1 if cx % 2 == 0 else T_DECK_M2), 303
                else:
                    if left != 2:
                        tid, rule_uid = T_GANTRY_L, 304
                    elif right != 2:
                        tid, rule_uid = T_GANTRY_R, 305
                    else:
                        tid, rule_uid = (T_GANTRY_M1 if cx % 2 == 0 else T_GANTRY_M2), 306
                tiles.append({
                    "px": [cx * 64, cy * 64],
                    "src": tile_src(tid),
                    "f": 0,
                    "t": tid,
                    "d": [rule_uid, cy * self.c_wid + cx],
                    "a": 1
                })
        return tiles

    def to_json(self):
        def layer_inst(ident, ltype, def_uid, tileset_uid=None, csv=None, auto_tiles=None, grid_tiles=None, ent_list=None):
            return {
                "__identifier": ident,
                "__type": ltype,
                "__cWid": self.c_wid,
                "__cHei": self.c_hei,
                "__gridSize": 64,
                "__opacity": 1,
                "__pxTotalOffsetX": 0,
                "__pxTotalOffsetY": 0,
                "__tilesetDefUid": tileset_uid,
                "__tilesetRelPath": "Textures/Slum_Tileset.png" if tileset_uid else None,
                "iid": make_uuid(f"{self.ident}.{ident}"),
                "levelId": self.uid,
                "layerDefUid": def_uid,
                "pxOffsetX": 0,
                "pxOffsetY": 0,
                "visible": True,
                "optionalRules": [],
                "intGridCsv": csv or [],
                "autoLayerTiles": auto_tiles or [],
                "seed": self.uid * 997 + def_uid,
                "overrideTilesetUid": None,
                "gridTiles": grid_tiles or [],
                "entityInstances": ent_list or []
            }

        ground_csv = self.ground.flatten().tolist()
        oneway_csv = self.oneway.flatten().tolist()

        return {
            "identifier": self.ident,
            "iid": make_uuid(self.ident),
            "uid": self.uid,
            "worldX": 0,
            "worldY": self.world_y,
            "worldDepth": 0,
            "pxWid": self.c_wid * 64,
            "pxHei": self.c_hei * 64,
            "__bgColor": "#7B6B52",
            "bgColor": None,
            "useAutoIdentifier": False,
            "bgRelPath": None,
            "bgPos": None,
            "bgPivotX": 0.5,
            "bgPivotY": 0.5,
            "__smartColor": "#C49A6C",
            "__bgPos": None,
            "__neighbours": [],
            "externalRelPath": None,
            "fieldInstances": [],
            "layerInstances": [
                layer_inst("Entities", "Entities", 10, ent_list=self.entities),
                layer_inst("Foreground_Props", "Tiles", 11, 2, grid_tiles=self.prop_tiles),
                layer_inst("OneWay_Platforms", "IntGrid", 12, 2, csv=oneway_csv, auto_tiles=self.evaluate_oneway_auto_tiles()),
                layer_inst("Ground", "IntGrid", 13, 2, csv=ground_csv, auto_tiles=self.evaluate_ground_auto_tiles()),
                layer_inst("Buildings_BG", "Tiles", 14, 2, grid_tiles=self.bg_tiles),
            ]
        }


def build_slum_early():
    lvl = SlumLevelBuilder("Level_01_Slum_Early", 0, c_wid=260, c_hei=22, world_y=0)

    # ---- Sector 0 (0..48): Slum Outskirts -> Stepped Guard Terrace ----
    lvl.fill_ground(0, 18, 18, val=4)       # Dusty road entrance
    lvl.fill_ground(18, 34, 16, val=1)      # Raised concrete terrace (+2m)
    lvl.fill_ground(34, 48, 17, val=1)      # Step down to gate (+1m)
    lvl.fill_ground(17, 18, 17, val=1)      # Mid step block
    lvl.build_fence(0, 4, 18)
    lvl.build_pole(2, 18)
    lvl.build_pipe(4, 10, 18)
    lvl.put_prop(12, 17, T_SAND_L)
    lvl.put_prop(13, 17, T_SAND_R)
    lvl.build_shack(20, 6, 16, stories=1, has_ladder=True, has_railing=False)
    lvl.build_supported_deck(21, 31, 13, 16, kind=1, has_rail=True, has_ladder=True)
    lvl.build_fence(35, 42, 17)
    lvl.build_pole(40, 17)
    lvl.put_prop(28, 15, T_BARRELS)
    lvl.put_prop(43, 16, T_CRATES)

    # ---- Sector 1 (48..104): Sunken Drainage Basin & Overpass Gantry ----
    lvl.fill_ground(48, 56, 17, val=1)
    lvl.fill_ground(56, 84, 19, val=1)      # Sunken drainage trench (-1m)
    lvl.fill_ground(84, 104, 16, val=1)     # Elevated east retaining deck (+2m)
    lvl.fill_ground(83, 84, 17, val=1)
    lvl.build_supported_deck(58, 74, 15, 19, kind=2, has_rail=False, has_ladder=True)
    lvl.build_supported_deck(71, 82, 12, 19, kind=1, has_rail=True, has_ladder=True)
    lvl.build_shack(88, 7, 16, stories=1, has_ladder=True, has_railing=False)
    lvl.build_pipe(60, 67, 19)
    lvl.put_prop(51, 16, T_GEN_L)
    lvl.put_prop(52, 16, T_GEN_R)
    lvl.put_prop(97, 15, T_BARRELS)

    # ---- Sector 2 (104..160): Stepped Slum Alley & Double-Deck Shelter ----
    lvl.fill_ground(104, 122, 16, val=1)
    lvl.fill_ground(122, 144, 18, val=4)
    lvl.fill_ground(144, 160, 15, val=1)
    lvl.fill_ground(143, 144, 16, val=1)
    lvl.build_shack(106, 6, 16, stories=2, has_ladder=True, has_railing=False)
    lvl.build_supported_deck(112, 124, 13, 16, kind=1, has_rail=True, has_ladder=True)
    lvl.build_supported_deck(126, 138, 11, 18, kind=2, has_rail=True, has_ladder=True)
    lvl.build_fence(124, 134, 18)
    lvl.put_prop(135, 17, T_SAND_L)
    lvl.put_prop(136, 17, T_SAND_R)
    lvl.put_prop(148, 14, T_TRASH)
    lvl.put_prop(151, 14, T_CRATES)

    # ---- Sector 3 (160..216): Broken Highway Ramp & Gantry Checkpoint ----
    lvl.fill_ground(160, 176, 15, val=1)
    lvl.fill_ground(176, 194, 17, val=1)
    lvl.fill_ground(194, 216, 15, val=1)
    lvl.build_supported_deck(168, 182, 12, 15, kind=2, has_rail=True, has_ladder=True)
    lvl.build_supported_deck(180, 196, 10, 17, kind=1, has_rail=True, has_ladder=True)
    lvl.build_shack(198, 7, 15, stories=2, has_ladder=True)
    lvl.build_pipe(178, 188, 17)
    lvl.put_prop(163, 14, T_BARRELS)
    lvl.put_prop(208, 14, T_GEN_L)
    lvl.put_prop(209, 14, T_GEN_R)

    # ---- Sector 4 (216..260): Slum East Border -> Open Road to Slum Late ----
    lvl.fill_ground(216, 232, 16, val=1)
    lvl.fill_ground(232, 260, 14, val=4)
    lvl.fill_ground(231, 232, 15, val=1)
    lvl.build_shack(242, 6, 14, stories=1, has_ladder=True, has_railing=False)
    lvl.build_supported_deck(224, 236, 12, 16, kind=1, has_rail=True, has_ladder=True)
    lvl.build_fence(217, 224, 16)
    lvl.build_pole(255, 14)
    lvl.put_prop(236, 13, T_SAND_L)
    lvl.put_prop(237, 13, T_SAND_R)
    lvl.put_prop(240, 13, T_CRATES)
    lvl.put_prop(251, 13, T_BARRELS)

    # ---- Entities: Player, 27 Enemies (3/5/6/6/7), 4 Gates, Exit ----
    lvl.add_entity("PlayerSpawn", 20, 4, 18, ICON_PLAYER, "#28D2F5", 64, 128)
    # S0 (3)
    lvl.add_enemy("Enemy_Knife", 15, 18, 0)
    lvl.add_enemy("Enemy_Baton", 25, 16, 0)
    lvl.add_enemy("Enemy_Pistol", 26, 13, 0)
    lvl.add_gate(47, 17, 0)
    # S1 (5)
    lvl.add_enemy("Enemy_Knife", 60, 19, 1)
    lvl.add_enemy("Enemy_Baton", 76, 19, 1)
    lvl.add_enemy("Enemy_Pistol", 66, 15, 1)
    lvl.add_enemy("Enemy_Pistol", 76, 12, 1)
    lvl.add_enemy("Enemy_Baton", 92, 16, 1)
    lvl.add_gate(103, 16, 1)
    # S2 (6)
    lvl.add_enemy("Enemy_Knife", 110, 16, 2)
    lvl.add_enemy("Enemy_Pistol", 117, 13, 2)
    lvl.add_enemy("Enemy_Knife", 128, 18, 2)
    lvl.add_enemy("Enemy_Pistol", 132, 11, 2)
    lvl.add_enemy("Enemy_Baton", 148, 15, 2)
    lvl.add_enemy("Enemy_Knife", 154, 15, 2)
    lvl.add_gate(159, 15, 2)
    # S3 (6)
    lvl.add_enemy("Enemy_Baton", 165, 15, 3)
    lvl.add_enemy("Enemy_Pistol", 174, 12, 3)
    lvl.add_enemy("Enemy_Knife", 184, 17, 3)
    lvl.add_enemy("Enemy_Pistol", 188, 10, 3)
    lvl.add_enemy("Enemy_Baton", 201, 15, 3)
    lvl.add_enemy("Enemy_Knife", 210, 15, 3)
    lvl.add_gate(215, 15, 3)
    # S4 (7)
    lvl.add_enemy("Enemy_Knife", 220, 16, 4)
    lvl.add_enemy("Enemy_Pistol", 229, 12, 4)
    lvl.add_enemy("Enemy_Baton", 234, 14, 4)
    lvl.add_enemy("Enemy_Knife", 239, 14, 4)
    lvl.add_enemy("Enemy_Pistol", 244, 14, 4)
    lvl.add_enemy("Enemy_Baton", 248, 14, 4)
    lvl.add_enemy("Enemy_Pistol", 252, 14, 4)
    lvl.add_exit(256, 14, "02_Slum_Late")
    return lvl


def build_slum_late():
    lvl = SlumLevelBuilder("Level_02_Slum_Late", 1, c_wid=260, c_hei=22, world_y=800)

    # ---- Sector 0 (0..48): Hilltop Corrugated Market ----
    lvl.fill_ground(0, 16, 17, val=1)
    lvl.fill_ground(16, 34, 15, val=1)
    lvl.fill_ground(34, 48, 16, val=1)
    lvl.fill_ground(15, 16, 16, val=1)
    lvl.build_fence(0, 4, 17)
    lvl.build_pole(2, 17)
    lvl.build_shack(17, 7, 15, stories=2, has_ladder=True, has_railing=True)
    lvl.build_supported_deck(24, 34, 12, 15, kind=1, has_rail=True, has_ladder=True)
    lvl.build_pipe(4, 11, 17)
    lvl.put_prop(36, 15, T_BARRELS)
    lvl.put_prop(39, 15, T_GEN_L)
    lvl.put_prop(40, 15, T_GEN_R)

    # ---- Sector 1 (48..104): 3-Tier Drainage Canal ----
    lvl.fill_ground(48, 56, 16, val=1)
    lvl.fill_ground(56, 86, 19, val=1)
    lvl.fill_ground(86, 104, 16, val=1)
    lvl.build_supported_deck(58, 76, 15, 19, kind=1, has_rail=False, has_ladder=True)
    lvl.build_supported_deck(66, 84, 12, 19, kind=2, has_rail=True, has_ladder=True)
    lvl.build_shack(88, 7, 16, stories=2, has_ladder=True, has_railing=True)
    lvl.build_fence(50, 56, 16)
    lvl.put_prop(62, 18, T_SAND_L)
    lvl.put_prop(63, 18, T_SAND_R)

    # ---- Sector 2 (104..160): Watchtower Courtyard & Skybridge ----
    lvl.fill_ground(104, 118, 15, val=1)
    lvl.fill_ground(118, 146, 18, val=4)
    lvl.fill_ground(146, 160, 15, val=1)
    # 3-Tier Central Watchtower Complex built modularly on grid
    lvl.build_shack(126, 8, 18, stories=2, has_ladder=True, has_railing=False)
    lvl.put_bg(128, 12, T_BOOTH)
    lvl.put_bg(129, 12, T_WALL1)
    lvl.put_bg(130, 12, T_DOOR)
    lvl.put_bg(131, 12, T_WALL2)
    lvl.put_bg(128, 11, T_ROOF_L)
    lvl.put_bg(129, 11, T_ROOF_M)
    lvl.put_bg(130, 11, T_ROOF_M)
    lvl.put_bg(131, 11, T_ROOF_R)
    lvl.build_supported_deck(116, 148, 13, 18, kind=1, has_rail=True, has_ladder=True)
    lvl.put_prop(120, 17, T_CRATES)
    lvl.put_prop(140, 17, T_BARRELS)

    # ---- Sector 3 (160..216): High Ridge -> Rail Overpass Culvert ----
    lvl.fill_ground(160, 184, 14, val=1)
    lvl.fill_ground(184, 216, 17, val=1)
    lvl.build_supported_deck(186, 206, 13, 17, kind=2, has_rail=True, has_ladder=True)
    lvl.build_supported_deck(188, 202, 10, 17, kind=1, has_rail=True, has_ladder=True)
    lvl.build_shack(164, 6, 14, stories=1, has_ladder=True)
    lvl.build_pipe(190, 198, 17)
    lvl.put_prop(209, 16, T_TRASH)

    # ---- Sector 4 (216..260): Towering Outer Fortress Wall & Factory Gate ----
    lvl.fill_ground(216, 232, 16, val=1)
    lvl.fill_ground(232, 260, 14, val=1)
    lvl.build_outer_wall(240, 251, 14, height_tiles=14)
    lvl.build_supported_deck(224, 238, 12, 16, kind=2, has_rail=True, has_ladder=True)
    lvl.build_fence(217, 224, 16)
    lvl.put_prop(235, 13, T_SAND_L)
    lvl.put_prop(236, 13, T_SAND_R)

    # ---- Entities: Player, 34 Enemies (6/7/7/7/7), 4 Gates, Exit ----
    lvl.add_entity("PlayerSpawn", 20, 4, 17, ICON_PLAYER, "#28D2F5", 64, 128)
    # S0 (6)
    lvl.add_enemy("Enemy_Knife", 10, 17, 0)
    lvl.add_enemy("Enemy_Baton", 20, 15, 0)
    lvl.add_enemy("Enemy_Pistol", 27, 12, 0)
    lvl.add_enemy("Enemy_Knife", 30, 15, 0)
    lvl.add_enemy("Enemy_Baton", 38, 16, 0)
    lvl.add_enemy("Enemy_Pistol", 42, 16, 0)
    lvl.add_gate(47, 16, 0)
    # S1 (7)
    lvl.add_enemy("Enemy_Knife", 60, 19, 1)
    lvl.add_enemy("Enemy_Baton", 70, 19, 1)
    lvl.add_enemy("Enemy_Knife", 80, 19, 1)
    lvl.add_enemy("Enemy_Pistol", 63, 15, 1)
    lvl.add_enemy("Enemy_Baton", 71, 15, 1)
    lvl.add_enemy("Enemy_Pistol", 74, 12, 1)
    lvl.add_enemy("Enemy_Pistol", 92, 16, 1)
    lvl.add_gate(103, 16, 1)
    # S2 (7)
    lvl.add_enemy("Enemy_Baton", 112, 15, 2)
    lvl.add_enemy("Enemy_Knife", 123, 18, 2)
    lvl.add_enemy("Enemy_Baton", 132, 18, 2)
    lvl.add_enemy("Enemy_Knife", 141, 18, 2)
    lvl.add_enemy("Enemy_Pistol", 122, 13, 2)
    lvl.add_enemy("Enemy_Pistol", 138, 13, 2)
    lvl.add_enemy("Enemy_Baton", 152, 15, 2)
    lvl.add_gate(159, 15, 2)
    # S3 (7)
    lvl.add_enemy("Enemy_Knife", 168, 14, 3)
    lvl.add_enemy("Enemy_Baton", 177, 14, 3)
    lvl.add_enemy("Enemy_Knife", 188, 17, 3)
    lvl.add_enemy("Enemy_Baton", 200, 17, 3)
    lvl.add_enemy("Enemy_Pistol", 192, 13, 3)
    lvl.add_enemy("Enemy_Pistol", 195, 10, 3)
    lvl.add_enemy("Enemy_Knife", 210, 17, 3)
    lvl.add_gate(215, 17, 3)
    # S4 (7)
    lvl.add_enemy("Enemy_Knife", 221, 16, 4)
    lvl.add_enemy("Enemy_Pistol", 230, 12, 4)
    lvl.add_enemy("Enemy_Baton", 234, 14, 4)
    lvl.add_enemy("Enemy_Knife", 238, 14, 4)
    lvl.add_enemy("Enemy_Pistol", 243, 14, 4)
    lvl.add_enemy("Enemy_Baton", 248, 14, 4)
    lvl.add_enemy("Enemy_Pistol", 252, 14, 4)
    lvl.add_exit(256, 14, "03_Factory_Early")
    return lvl


def main():
    proj = {
        "__header__": {
            "fileType": "LDtk Project JSON",
            "app": "LDtk",
            "doc": "https://ldtk.io/json",
            "schema": "https://ldtk.io/files/JSON_SCHEMA.json",
            "appAuthor": "Sebastien 'deepnight' Benard",
            "appVersion": "1.5.3",
            "url": "https://ldtk.io"
        },
        "iid": make_uuid("CROW_Slum.project"),
        "jsonVersion": "1.5.3",
        "appBuildId": 473702,
        "nextUid": 500,
        "identifierStyle": "Capitalize",
        "toc": [],
        "worldLayout": "Free",
        "worldGridWidth": 256,
        "worldGridHeight": 256,
        "defaultLevelWidth": 16640,
        "defaultLevelHeight": 1408,
        "defaultPivotX": 0.5,
        "defaultPivotY": 1,
        "defaultGridSize": 64,
        "defaultEntityWidth": 64,
        "defaultEntityHeight": 64,
        "bgColor": "#5E4F3D",
        "defaultLevelBgColor": "#7B6B52",
        "minifyJson": False,
        "externalLevels": False,
        "exportTiled": False,
        "simplifiedExport": False,
        "imageExportMode": "None",
        "exportLevelBg": False,
        "pngFilePattern": None,
        "backupOnSave": False,
        "backupLimit": 10,
        "backupRelPath": None,
        "levelNamePattern": "%world_Level_%idx",
        "tutorialDesc": "CROW Slum Stages (Early & Late) - IntGrid Ground & OneWay_Platforms auto-tile on paint!",
        "customCommands": [],
        "flags": ["ExportOldTableOfContentData", "UseMultilinesType"],
        "defs": make_defs(),
        "levels": [
            build_slum_early().to_json(),
            build_slum_late().to_json()
        ],
        "worlds": [],
        "dummyWorldIid": make_uuid("CROW_Slum.dummyWorld")
    }
    with open(OUT_LDTK, "w", encoding="utf-8") as f:
        json.dump(proj, f, indent=2)

    # Generate accompanying .ldtkt tileset definition required by LDtkToUnity
    ldtkt_dir = os.path.join(os.path.dirname(OUT_LDTK), "CROW_Slum")
    os.makedirs(ldtkt_dir, exist_ok=True)
    im_alpha = np.array(Image.open(TILESET_PNG).convert("RGBA"))[:, :, 3]
    rects = []
    for row in range(16):
        for col in range(16):
            cell_a = im_alpha[row * 64:(row + 1) * 64, col * 64:(col + 1) * 64]
            if np.any(cell_a > 10):
                rects.append({"x": col * 64, "y": row * 64, "w": 64, "h": 64})
    ldtkt_obj = {
        "Rects": rects,
        "Def": proj["defs"]["tilesets"][0]
    }
    ldtkt_path = os.path.join(ldtkt_dir, "Slum_Tileset.ldtkt")
    with open(ldtkt_path, "w", encoding="utf-8") as f:
        json.dump(ldtkt_obj, f, indent=2)

    # Ensure CROW_Slum.ldtk.meta & Slum_Tileset.ldtkt.meta use 64 PPU & 64x64 sprite rects
    import re
    ldtk_meta = OUT_LDTK + ".meta"
    if os.path.exists(ldtk_meta):
        with open(ldtk_meta, "r", encoding="utf-8") as f:
            txt = f.read()
        txt = re.sub(r"_pixelsPerUnit:\s*\d+", "_pixelsPerUnit: 64", txt)
        with open(ldtk_meta, "w", encoding="utf-8") as f:
            f.write(txt)

    ldtkt_meta = ldtkt_path + ".meta"
    if os.path.exists(ldtkt_meta):
        with open(ldtkt_meta, "r", encoding="utf-8") as f:
            txt = f.read()
        if "_pixelsPerUnit: 32" in txt:
            txt = txt.replace("_pixelsPerUnit: 32", "_pixelsPerUnit: 64")
            txt = re.sub(r"(\bx:\s*)(\d+)", lambda m: f"{m.group(1)}{int(m.group(2)) * 2}", txt)
            txt = re.sub(r"(\by:\s*)(\d+)", lambda m: f"{m.group(1)}{int(m.group(2)) * 2}", txt)
            txt = re.sub(r"(\bwidth:\s*)32\b", r"\g<1>64", txt)
            txt = re.sub(r"(\bheight:\s*)32\b", r"\g<1>64", txt)
            with open(ldtkt_meta, "w", encoding="utf-8") as f:
                f.write(txt)

    print(f"Generated 64 PPU {OUT_LDTK} & {ldtkt_path} ({len(rects)} tiles).")


if __name__ == "__main__":
    main()
