"""Rebuild the runtime artwork from the untouched source sheets."""
import argparse
import io
import json
from pathlib import Path
import zipfile

import cv2 as cv
import numpy as np
from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parents[1]
SOURCE = ROOT / "watermelon_cat_codex"
GESTURES = ROOT / "assets" / "v2-gestures"
SIZE = (344, 344)
CENTER = 170
FLOOR = 315
cv.setNumThreads(2)

# Ordered correspondences on the aligned canvas: stalk tip and root, ears,
# brim, eyes, nose, chin, forepaws, belly, and planted foot or rear contact.
LANDMARKS = {
    "idle":   [(182,47),(172,70),(110,86),(222,86),(96,154),(169,130),(239,154),(141,160),(200,160),(171,178),(170,201),(103,246),(232,246),(170,260),(137,309),(197,309)],
    "sleep2": [(183,54),(172,81),(112,101),(229,106),(96,170),(167,144),(239,168),(142,173),(199,173),(173,188),(169,215),(105,258),(232,255),(170,263),(138,308),(200,309)],
    "sleep3": [(193,54),(178,79),(116,102),(226,108),(100,164),(171,124),(240,159),(140,149),(195,148),(172,159),(174,206),(99,207),(241,207),(170,269),(136,308),(201,308)],
    "sleep4": [(188,75),(177,104),(117,125),(227,126),(98,191),(171,166),(242,192),(141,199),(206,199),(174,214),(173,236),(119,265),(223,270),(173,276),(139,310),(201,309)],
    "low":    [(194,128),(179,154),(106,155),(239,184),(94,215),(170,216),(235,233),(133,244),(205,254),(173,263),(170,279),(106,287),(220,288),(169,294),(124,309),(207,309)],
    "tuck":   [(196,151),(182,174),(105,171),(238,201),(91,237),(169,235),(234,250),(141,260),(204,272),(171,279),(171,296),(101,290),(220,295),(164,302),(120,309),(217,309)],
    "sleep5": [(164,127),(153,164),(97,170),(209,170),(76,259),(151,226),(231,249),(120,265),(184,259),(154,275),(160,298),(112,304),(206,302),(230,268),(132,312),(263,302)],
    "sleep6": [(164,129),(151,165),(91,169),(211,172),(76,260),(149,226),(232,249),(120,267),(184,260),(151,276),(158,298),(110,304),(205,302),(233,268),(132,312),(270,302)],
    "wake1":  [(178,130),(166,154),(77,190),(225,183),(83,246),(158,210),(235,241),(130,245),(200,245),(168,259),(168,283),(110,299),(203,299),(223,271),(131,309),(242,302)],
    "wake2":  [(178,125),(163,150),(89,174),(225,175),(88,238),(157,205),(231,237),(137,242),(199,240),(171,251),(166,276),(112,293),(210,296),(171,290),(126,309),(229,308)],
    "wake3":  [(191,104),(177,126),(109,156),(236,150),(95,214),(174,175),(245,213),(149,227),(212,224),(181,240),(175,265),(113,295),(223,295),(174,287),(128,309),(213,309)],
    "type1":  [(182,47),(176,72),(108,92),(232,90),(95,165),(168,137),(247,165),(141,167),(205,166),(174,185),(173,215),(131,258),(218,260),(172,271),(113,303),(229,303)],
}

GENERATED = {
    "eye-rub.png": [(754,45),(685,151),(449,222),(925,224),(380,532),(690,405),(994,535),
                    (578,525),(833,523),(705,590),(689,705),(527,553),(977,900),(692,929),(564,1139),(815,1144)],
    "eye-rub-lift.png": [(755,45),(690,155),(447,226),(925,226),(381,540),(688,415),(995,540),
                         (578,531),(835,530),(705,599),(688,716),(521,721),(987,897),(694,945),(569,1151),(816,1151)],
    "soft-yawn.png": [(744,44),(667,159),(439,241),(905,241),(375,531),(671,393),(974,532),
                      (558,503),(818,500),(686,554),(684,703),(386,701),(943,714),(665,926),(529,1135),(796,1139)],
}


# Each route lists actual poses and the seconds between them.
MOTIONS = {
    "walk": "walk1 .11 walk2 .11 walk3 .11 walk4 .11 walk1",
    "turn": "walk1 .12 walk5 .14 walk6 .14 walk7 .13 walk8 .12 idle",
    "blink": "idle .070 blink1 .065 blink2 .055 blink1 .085 idle",
    "bored": "idle .31 bored1 .44 bored2 .30 bored1 .28 idle",
    "pet": "idle .14 blink1 .16 blink2 .27 blink1 .21 idle",
    "stretch": "idle .72 idle",
    "typeIn": "idle .15 bend .14 type1 .18 type1",
    "typeOut": "type1 .24 type1 .16 bend .20 idle",
    "typeA": "type1 .046 type2 .093 type1",
    "typeB": "type1 .046 type3 .093 type1",
    "warmIn": "type1 .12 type4 .10 type5",
    "warmOut": "type5 .12 type4 .12 type1",
    "warmA": "type5 .063 type4 .095 type5",
    "warmB": "type5 .063 type6 .095 type5",
    "rageIn": "type5 .12 type6",
    "rageOut": "type6 .15 type5",
    "rageA": "type6 .059 type7 .105 type6",
    "rageB": "type6 .064 type8 .115 type6",
    "tap": "idle .06 tap2 .09 tap3 .10 tap4 .14 tap5 .23 tap6 .23 idle",
    "surprise": "idle .075 tap2 .17 tap3 .10 tap2 .21 idle",
    "yawn": "idle .18 sleep1 .16 sleep2 .13 softYawn .12 sleep3 .24 softYawn .16 sleep2 .22 idle",
    "eyeRub": "idle .16 rubMid .15 eyeRub .24 eyeRub .15 rubMid .17 idle",
    "stomp": "idle .06 tap2 .08 tap3 .10 tap4 .10 shout .10 tap6 .12 tap7 .12 tap8 .17 tap7 .13 tap8 .27 tap6 .23 idle",
    "drowse": "idle .28 sleep1 .25 sleep2 .16 sleepyMid .15 sleepyRub .24 sleepyRub .14 sleepyMid .16 sleep2 .14 softYawn .14 sleep3 .30 softYawn .17 sleep2",
    "lie": "sleep2 .40 sleep4 .36 low .40 tuck .45 sleep5",
    "deep": "sleep5 .42 sleep6 .43 sleep7 .60 sleep8",
    "shallowWake": "sleep2 .14 tap2 .15 idle",
    "sleepWake": "sleep5 .13 wake1 .21 wake2 .22 wake3 .21 bend .23 idle",
    "deepWake": "sleep8 .10 sleep6 .10 sleep5 .13 wake1 .21 wake2 .22 wake3 .21 bend .23 idle",
    "exitTurn": "idle .12 walk8 .13 walk7 .14 walk6 .14 walk5 .12 walk1",
}


def component_cleanup(rgba, effects=False):
    rgb, alpha = rgba[:, :, :3].copy(), rgba[:, :, 3]
    _, labels, stats, _ = cv.connectedComponentsWithStats((alpha >= 91).astype(np.uint8))
    main = int(np.argmax(stats[1:, cv.CC_STAT_AREA])) + 1
    core = labels == main
    if effects:
        for label, (x, y, width, height, area) in enumerate(stats[1:], 1):
            if area >= 60 and y > 1 and x > 1 and x + width < alpha.shape[1] and height > 4:
                core |= labels == label
    # Keep an antialiased rim around the foreground. Replace saturated matte
    # contamination with nearest interior color before scaling the edge.
    near = cv.dilate(core.astype(np.uint8), np.ones((5, 5), np.uint8)) > 0
    opaque = cv.erode((core & (alpha >= 224)).astype(np.uint8), np.ones((3, 3), np.uint8)) > 0
    _, interior = cv.distanceTransformWithLabels((~opaque).astype(np.uint8), cv.DIST_L2, 5,
                                                  labelType=cv.DIST_LABEL_PIXEL)
    palette = np.zeros((int(interior.max()) + 1, 3), np.uint8)
    palette[interior[opaque]] = rgb[opaque]
    matte = palette[interior]
    edge = np.clip((224 - alpha.astype(np.float32)) / 150, 0, 1)[..., None]
    rgb = np.rint(rgb * (1 - edge) + matte * edge).astype(np.uint8)
    alpha = np.where(near, np.minimum(np.maximum(alpha.astype(np.float32) - 13, 0) * 1.065, 255), 0)
    rgb[alpha == 0] = 0
    return np.dstack([rgb, alpha.astype(np.uint8)]), stats[main].tolist()


def normalized(rgba, scale, anchor, ground, target):
    data = rgba.astype(np.float32) / 255
    data[:, :, :3] *= data[:, :, 3:]
    matrix = np.float32([[scale, 0, target - anchor * scale], [0, scale, FLOOR - ground * scale]])
    return cv.warpAffine(data, matrix, SIZE, flags=cv.INTER_LINEAR)


def over(top, bottom):
    return top + bottom*(1-top[:,:,3:])


def keyboard_layer(art, rigs):
    # Trace the visible key bed and housing in the normalized core artwork.
    # The corners hidden by the feet stay outside the cutout.
    polygon = np.int32([(113,267),(137,267),(150,263),(199,263),(207,267),(222,267),
                        (232,283),(224,292),(119,292),(110,287),(105,279)])
    matte = np.zeros((344,344),np.uint8)
    cv.fillPoly(matte,[polygon],255,cv.LINE_AA)
    coverage = (matte.astype(np.float32)/255)[...,None]
    keyboard = art["type1"]*coverage
    xx, yy = np.meshgrid(np.arange(344,dtype=np.float32),np.arange(344,dtype=np.float32))
    # Cover the concealed strip using the same seated pose's belly and fur.
    # Keep the painted foreground feet and paws outside the traced prop mask.
    abdomen=cv.remap(art["sleep4"],170+(xx-170)*1.04,yy-2,cv.INTER_LINEAR)
    shade=(.98-.24*np.clip((yy-274)/22,0,1))[...,None].astype(np.float32)
    abdomen[:,:,:3]*=shade
    for i in range(1,9):
        name="type"+str(i)
        body=art[name]
        art[name]=body*(1-coverage)+abdomen*coverage
    # Retain the original neutral face through the bent-knee core pose.
    original=art["idle"]
    head_mask=np.clip((205-yy)/12,0,1)[...,None].astype(np.float32)
    shifted=cv.warpAffine(original*head_mask,np.float32([[1,0,2],[0,1,29]]),SIZE)
    crouch=art["sleep4"].copy()
    crouch*=np.clip((yy-225)/13,0,1)[...,None]
    art["bend"]=over(shifted,crouch)
    v=list(rigs["idle"])
    for i in (0,2,4): v[i]+=2
    for i in (1,3,5): v[i]+=29
    rigs["bend"]=tuple(v)
    LANDMARKS["bend"]=[(x+2,y+29) if i<11 else LANDMARKS["sleep4"][i]
                         for i,(x,y) in enumerate(LANDMARKS["idle"])]
    return keyboard


def generated_pose(art,rigs,report,name,filename,top):
    source=GENERATED[filename]
    clean,bounds=component_cleanup(np.array(Image.open(GESTURES/filename).convert("RGBA")))
    ground=bounds[1]+bounds[3]-1
    scale=(FLOOR-top)/(ground-bounds[1])
    center=(source[-2][0]+source[-1][0])*.5
    def transformed(p):
        return ((p[0]-center)*scale+CENTER,(p[1]-ground)*scale+FLOOR)
    art[name]=normalized(clean,scale,center,ground,CENTER)
    anchor=transformed(source[10])
    points=[transformed(p) for p in source]
    LANDMARKS[name]=points
    rigs[name]=(anchor[0],anchor[1]+4,*points[7],*points[8],16,9,0,.38)
    report.append((name,filename,"full",bounds,round(scale,3),round(center),ground,CENTER))


def main(output, review):
    entries = json.loads((SOURCE / "manifest.json").read_text(encoding="utf-8"))
    art = {}
    rigs = {}
    report = []
    overview = ["文件\t尺寸\t色彩\t零透明像素%\t半透明像素%\t处理"]
    for path in sorted(SOURCE.rglob("*.png")):
        im = Image.open(path)
        alpha = np.asarray(im.convert("RGBA"))[:, :, 3]
        overview.append("\t".join([path.relative_to(SOURCE).as_posix(), f"{im.width}×{im.height}", im.mode,
                                   f"{100 * np.mean(alpha == 0):.1f}", f"{100 * np.mean((alpha > 0) & (alpha < 240)):.1f}",
                                   "按原图重切" if path.parent.name == "01_core" else
                                   "选用过渡姿态" if path.name == "07_sleep_wake.png" else "质检参考"]))
    sheets = {e["file"].split("/")[-1][:2]: (np.array(Image.open(SOURCE / e["file"]).convert("RGBA")),
              e["columns"], e["rows"]) for e in entries if e["file"].startswith(("01_core/", "02_extensions/"))}

    def pose(name, sheet, index, scale, x, floor=None, target=CENTER, rig=None, fx=False):
        img, cols, rows = sheets[sheet]
        h, w = img.shape[:2]
        row, col = divmod(index - 1, cols)
        edges = {"01": [0, 602, h], "06": [0, 462, h]}
        ys = edges.get(sheet, [round(h * i / rows) for i in range(rows + 1)])
        crop = img[ys[row]:ys[row + 1], round(w * col / cols):round(w * (col + 1) / cols)]
        crop, bbox = component_cleanup(crop, fx)
        ground = floor if floor is not None else bbox[1] + bbox[3] - 1
        art[name] = normalized(crop, scale, x, ground, target)
        if rig:
            pivot, left, right, radius, eye_strength, head_strength = rig
            def point(source_x, source_y):
                return ((source_x - x) * scale + target, (source_y - ground) * scale + FLOOR)
            rigs[name] = (*point(x, pivot), *point(*left), *point(*right),
                          radius[0] * scale, radius[1] * scale, eye_strength, head_strength)
        else:
            rigs[name] = (target, 208, target-26, 163, target+26, 163, 17, 10, 0, 0)
        report.append((name, sheet, index, bbox, round(scale, 3), x, ground, target))

    pose("idle", "01", 1, .481, 354, rig=(355, (296, 262), (418, 261), (35, 20), 1, 1))
    for i, x in enumerate([236, 231, 216, 201, 229, 226, 224, 223], 1):
        pose("walk" + str(i), "02", i, .66, x)
    for name, i, x, power in [("blink1", 3, 224, .30), ("blink2", 4, 225, 0),
                              ("bored1", 6, 224, .60), ("bored2", 8, 226, .7)]:
        pose(name, "03", i, .659, x, rig=(269, (183, 196), (267, 195), (24, 13), power, 1))
    for i in range(1, 9):
        pose("type" + str(i), "04", i, .639, 235,
             rig=(279, (189, 201+i*.4), (291, 199+i*.6), (26, 17), .9, .66),
             fx=False)
    for i, x in enumerate([227, 226, 225, 232, 232, 231, 229, 225], 1):
        pose("tap" + str(i), "05", i, .695, x,
             rig=(265, (x-42, 198), (x+42, 198), (24, 13), .75 if i in (2, 5, 6, 7, 8) else 0, .55),
             fx=2 <= i <= 5 or i == 7)
    for i in range(1, 9):
        sleeping = i >= 5
        pose("sleep" + str(i), "06", 6 if i >= 7 else i, .643 if sleeping else .606, 173 if sleeping else 228,
             target=150 if sleeping else CENTER,
             rig=None if sleeping else (274, (185, 215), (270, 215), (25, 15), .68 if i <= 2 else 0, .43))
    for name, i, x, target in [("low", 6, 155, 167), ("tuck", 7, 139, 158),
                               ("wake1", 13, 137, 150), ("wake2", 14, 151, 163), ("wake3", 15, 151, 169)]:
        pose(name, "07", i, .792, x, target=target, fx=name == "wake1")
    keyboard=keyboard_layer(art,rigs)
    generated_pose(art,rigs,report,"eyeRub","eye-rub.png",44)
    generated_pose(art,rigs,report,"sleepyRub","eye-rub.png",57)
    generated_pose(art,rigs,report,"rubMid","eye-rub-lift.png",44)
    generated_pose(art,rigs,report,"sleepyMid","eye-rub-lift.png",57)
    generated_pose(art,rigs,report,"softYawn","soft-yawn.png",52)

    # Match the reference video's brief closed-eye shout using the supplied
    # closed-eye tap and the open mouth pixels from the core yawn, aligned on the nose.
    shout = art["tap4"].copy()
    mouth = cv.warpAffine(art["sleep3"], np.float32([[.86, 0, 23.4], [0, .79, 34.0]]), SIZE)
    yy, xx = np.indices(shout.shape[:2])
    mask = np.clip((1.0 - ((xx - 168) / 18) ** 2 - ((yy - 182) / 19) ** 2) * 3, 0, 1)
    mask = (mask * (mouth[:, :, 3] > .98)).astype(np.float32)[..., None]
    art["shout"], rigs["shout"] = shout * (1-mask) + mouth * mask, rigs["tap4"]

    output.parent.mkdir(parents=True, exist_ok=True)
    icon = image(art["idle"]).crop((83, 38, 258, 217))
    icon.save(output.with_name("pet.ico"), sizes=[(16,16), (24,24), (32,32), (48,48), (64,64), (128,128)])
    if review:
        review.mkdir(parents=True, exist_ok=True)
        (review / "source.tsv").write_text("\n".join(overview) + "\n", encoding="utf-8-sig")
        summary = ["姿态\t原图编号\t格\t有效主体框 (x,y,w,h)\t比例\t水平锚点\t原始脚底\t目标锚点"]
        summary.extend("\t".join(map(str, row)) for row in report)
        (review / "anchors.tsv").write_text("\n".join(summary) + "\n", encoding="utf-8-sig")
        montage(art, review / "poses.jpg")

    routes = {}
    pending = output.with_suffix(".tmp")
    with zipfile.ZipFile(pending, "w", zipfile.ZIP_STORED) as pack:
        frame_rows = []
        def write_frame(name, data):
            image_frame = image(data)
            left, top, right, bottom = image_frame.getbbox(alpha_only=True)
            buffer = io.BytesIO()
            image_frame.crop((left, top, right, bottom)).save(buffer, "PNG", compress_level=4)
            pack.writestr("frames/" + name + ".png", buffer.getvalue())
            frame_rows.append(f"{name}\t{left}\t{top}")
        prop=io.BytesIO()
        image(keyboard).save(prop,"PNG",compress_level=5)
        pack.writestr("keyboard.png",prop.getvalue())
        for name, data in art.items():
            write_frame(name, data)
        edges = {}
        for motion, steps in MOTIONS.items():
            items = steps.split()
            routes[motion] = items
            for a, seconds, b in zip(items[0::2], items[1::2], items[2::2]):
                if a == b:
                    continue
                edge = tuple(sorted((a, b)))
                frames_per_second = 70 if motion == "walk" else 60
                edges[edge] = max(edges.get(edge, 0), max(4, int(float(seconds)*frames_per_second)))
        for (first, last), count in edges.items():
            whole_gesture=any(n in {"eyeRub","sleepyRub","softYawn","rubMid","sleepyMid"} for n in (first,last))
            frames = interpolate(art[first], art[last], count, LANDMARKS.get(first), LANDMARKS.get(last),whole_gesture)
            for i, frame in enumerate(frames, 1):
                name=f"{first}_{last}_{i}"
                write_frame(name,frame)
        pack.writestr("frames.tsv", "\n".join(frame_rows))
        pack.writestr("edges.tsv", "\n".join(f"{a}_{b}\t{n}" for (a, b), n in edges.items()))
        pack.writestr("rig.tsv", "\n".join(k + "\t" + "\t".join(f"{v:.3f}" for v in p) for k, p in rigs.items()))
        pack.writestr("motions.tsv", "\n".join(k + "\t" + "\t".join(v) for k, v in routes.items()))
    pending.replace(output)


def landmark_maps(a_points, b_points, t, gesture=False):
    border = [(0,0), (343,0), (343,343), (0,343), (0,170), (343,170), (170,0), (170,343)]
    a = np.float32(a_points+border)
    b = np.float32(b_points+border)
    target = a*(1-t) + b*t
    if gesture:
        # The wrist travels around the shoulder and cheek, instead of taking
        # a straight line through the torso on the way to the raised pose.
        for index,side in ((11,-1),(12,1)):
            travel=abs(float(a[index,1]-b[index,1]))
            if travel>12:
                target[index,0]+=side*min(16,travel*.44)*4*t*(1-t)
                target[index,1]-=min(6,travel*.13)*4*t*(1-t)
    lookup = {tuple(p): i for i, p in enumerate(np.rint(target).astype(int).tolist())}
    subdiv = cv.Subdiv2D((0, 0, *SIZE))
    for p in lookup:
        subdiv.insert(p)
    yy, xx = np.indices((SIZE[1], SIZE[0]), dtype=np.float32)
    coords = np.dstack((xx, yy))
    maps = [coords.copy(), coords.copy()]
    for triangle in subdiv.getTriangleList():
        points = triangle.reshape(3,2)
        indices = [lookup.get(tuple(p.astype(int))) for p in points]
        if any(i is None for i in indices):
            continue
        x, y, w, h = cv.boundingRect(points)
        section = np.s_[y:y+h, x:x+w]
        local = np.zeros((h,w), np.uint8)
        cv.fillConvexPoly(local, np.int32(points - (x,y)), 1)
        inside = local != 0
        for src, dest in zip((a,b), maps):
            matrix = cv.getAffineTransform(points, src[indices])
            dest[section][inside] = (coords[section][inside] @ matrix[:, :2].T + matrix[:, 2]).astype(np.float32)
    return maps


def interpolate(a, b, count, points_a, points_b, whole_gesture=False):
    yy, xx = np.indices(a.shape[:2], dtype=np.float32)

    def gray(img):
        rgb = img[:, :, :3] + (1-img[:, :, 3:]) * .33
        lum = cv.cvtColor(rgb, cv.COLOR_RGB2GRAY)
        return np.uint8(np.clip(.85 * lum + .15 * img[:, :, 3], 0, 1) * 255)

    guided = points_a is not None and points_b is not None
    if not guided:
        dis = cv.DISOpticalFlow_create(cv.DISOPTICAL_FLOW_PRESET_MEDIUM)
        dis.setFinestScale(0)
        dis.setPatchSize(16)
        ga, gb = gray(a), gray(b)
        ab, ba = dis.calc(ga, gb, None), dis.calc(gb, ga, None)
        dx = (ab[:, :, 0] - ba[:, :, 0]) * .5
        dy = (ab[:, :, 1] - ba[:, :, 1]) * .5
    # Keep separate silhouettes out of the same output pixel. Crossfade
    # corresponding colors only after the two poses have been registered.
    for step in range(1,count+1):
        t = step/(count+1)
        def remap(image, x, y):
            return cv.remap(image, x.astype(np.float32, copy=False), y.astype(np.float32, copy=False), cv.INTER_LINEAR)
        if guided:
            ma, mb = landmark_maps(points_a, points_b, t,whole_gesture)
            pa, pb = remap(a, ma[:,:,0], ma[:,:,1]), remap(b, mb[:,:,0], mb[:,:,1])
        else:
            ax, ay = xx-dx*t, yy-dy*t
            bx, by = xx+dx*(1-t), yy+dy*(1-t)
            pa = remap(a, xx-remap(ab[:, :, 0], ax, ay)*t, yy-remap(ab[:, :, 1], ax, ay)*t)
            pb = remap(b, xx-remap(ba[:, :, 0], bx, by)*(1-t), yy-remap(ba[:, :, 1], bx, by)*(1-t))
        if whole_gesture:
            # These full poses move a paw across the cheek. Use exactly one
            # opaque, warped pose at a time so the other limb cannot show through.
            yield keep_floor(pa if t < .5 else pb,xx,yy)
            continue
        wa, wb = pa[:, :, 3]*(1-t), pb[:, :, 3]*t
        weight = wa + wb
        agree = np.minimum(pa[:, :, 3], pb[:, :, 3])
        if guided:
            def distance(pixels):
                inside = np.uint8(pixels[:, :, 3] > .49)
                return np.clip(cv.distanceTransform(inside, cv.DIST_L2, 3) -
                               cv.distanceTransform(1-inside, cv.DIST_L2, 3), -24, 24)
            silhouette = np.clip(.5+((1-t)*distance(pa)+t*distance(pb))*.63, 0, 1)
        else:
            silhouette = np.clip((weight - .32) / .57, 0, 1)
        alpha = np.where(agree > .83, weight, silhouette)
        # Favor one registered texture where the sources disagree sharply
        # (for instance teeth or a closed eyelid) to avoid double features.
        conflict = np.maximum(np.max(np.abs(pa[:,:,:3]-pb[:,:,:3]), axis=2)-.15, 0)
        choice = np.clip(t+(t-.5)*conflict*6, 0, 1)[:,:,None]
        color = (pa[:, :, :3]*(1-choice) + pb[:, :, :3]*choice) / np.maximum(
            pa[:,:,3:]*(1-choice)+pb[:,:,3:]*choice, .0001)
        image = np.dstack([color*alpha[:, :, None], alpha])
        yield keep_floor(image,xx,yy)


def keep_floor(frame,xx,yy):
    rows = np.where(np.any(frame[:,:,3] > .05,axis=1))[0]
    if rows[-1] <= FLOOR+2:
        return frame
    y=(yy+np.maximum(0,yy-275)*(rows[-1]-FLOOR)/(FLOOR-275)).astype(np.float32,copy=False)
    return cv.remap(frame,xx,y,cv.INTER_LINEAR)


def image(data):
    alpha = data[:, :, 3:]
    rgb = data[:, :, :3] / np.maximum(alpha, .0001)
    return Image.fromarray(np.uint8(np.rint(np.clip(np.concatenate((rgb, alpha), axis=2), 0, 1) * 255)))


def montage(art, path):
    out = Image.new("RGB", (8 * 144, ((len(art)+7)//8) * 160), "#272d36")
    draw = ImageDraw.Draw(out)
    for i, (name, arr) in enumerate(art.items()):
        x, y = (i % 8) * 144, (i // 8) * 160
        im = image(arr).resize((144, 144), Image.Resampling.LANCZOS)
        draw.rectangle((x, y, x+143, y+143), fill=("#586373" if i//8 % 2 else "#edf0eb"))
        out.paste(im, (x, y), im)
        draw.text((x+4, y+146), name, fill="white")
    out.save(path, quality=94)


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--output", type=Path, default=ROOT / "art" / "art.pack")
    parser.add_argument("--review", type=Path)
    args = parser.parse_args()
    main(args.output, args.review)
