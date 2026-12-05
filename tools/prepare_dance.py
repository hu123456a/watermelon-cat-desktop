"""Bake the original dance into transparent, motion-interpolated desktop textures."""
import argparse
import io
import subprocess
import zipfile
from pathlib import Path

import cv2 as cv
import imageio_ffmpeg
import numpy as np
from PIL import Image

from prepare_art import CENTER, FLOOR, LANDMARKS, ROOT, SIZE, image, landmark_maps

SOURCE = ROOT / "assets" / "dance" / "参考舞步.mp4"
SOURCE_RATE, DANCE_RATE = 24, 60
WIDTH, HEIGHT = 455, 469
HALF_SPAN = 22
START_FRAME = 4
KERNEL = cv.getStructuringElement(cv.MORPH_ELLIPSE, (5, 5))
FINE = cv.getStructuringElement(cv.MORPH_ELLIPSE, (3, 3))
PAW = cv.getStructuringElement(cv.MORPH_ELLIPSE, (9, 9))
FOOT = cv.getStructuringElement(cv.MORPH_ELLIPSE, (15, 15))

# Measurements in the working crop. One transform preserves the original
# travel, jumps and turns; pose detection never recenters individual images.
SCALE, CENTER_X, GROUND = .745, 222, 404
FIRST = [(267,42),(245,69),(175,87),(325,92),(149,187),(241,147),(342,182),
         (202,178),(280,181),(237,216),(237,254),(135,300),(362,296),(244,323),(177,384),(287,385)]
LAST = [(234,44),(219,74),(146,88),(308,96),(132,176),(221,144),(320,173),
        (177,175),(259,177),(219,215),(218,247),(82,248),(349,251),(215,325),(165,382),(262,388)]


def decode():
    ffmpeg = imageio_ffmpeg.get_ffmpeg_exe()
    proc = subprocess.run([ffmpeg, "-v", "error", "-i", str(SOURCE), "-vf",
                           "crop=650:670:225:690,scale=455:469,setsar=1",
                           "-pix_fmt", "rgb24", "-f", "rawvideo", "-an", "-"],
                          capture_output=True, check=True)
    return np.frombuffer(proc.stdout, np.uint8).reshape(-1, HEIGHT, WIDTH, 3)


def masks(frames, model):
    # This runs only in asset preparation, using the local DIS model export.
    import onnxruntime as ort

    opts = ort.SessionOptions()
    opts.intra_op_num_threads = 6
    session = ort.InferenceSession(str(model), sess_options=opts, providers=["CPUExecutionProvider"])
    for frame in frames:
        rgb = cv.resize(frame, (1024, 1024), interpolation=cv.INTER_LANCZOS4)
        tensor = np.ascontiguousarray((rgb.astype(np.float32)/255-.5).transpose(2, 0, 1)[None])
        alpha = session.run(["output_image"], {"input_image": tensor})[0].squeeze()
        alpha = (alpha-alpha.min())/max(float(alpha.max()-alpha.min()), .001)
        yield cv.resize(np.uint8(alpha*255+.5), (WIDTH, HEIGHT), interpolation=cv.INTER_AREA)


def foreground(rgb, model_mask):
    r, g, b = rgb.astype(np.float32).transpose(2, 0, 1)
    yy, xx = np.ogrid[:HEIGHT, :WIDTH]
    # Wood and its shadow share a warm chroma. This discriminator also
    # restores dark ears and feet which the soft mask can omit in a turn.
    tolerance = np.where(yy > 348, 23, 25)
    neutral = (r-g < tolerance+.065*r) & (b < r+7)
    guided = (model_mask > 130) & (r-g < tolerance+10+.055*r) & (b < 1.025*r+8)
    in_scene = (xx > 32)&(xx < 418)&(yy > 26)&(yy < 431)
    matte = cv.morphologyEx(np.uint8((neutral | guided)&in_scene), cv.MORPH_CLOSE, KERNEL)
    matte = main_component(matte)
    # Remove tiny internal holes in fur/coat, while leaving gaps between
    # limbs and the body transparent.
    _, holes, sizes, _ = cv.connectedComponentsWithStats(1-matte)
    for i in range(1, len(sizes)):
        if sizes[i, cv.CC_STAT_AREA] < 260:
            matte[holes == i] = 1
    trimmed = cv.morphologyEx(matte, cv.MORPH_OPEN, KERNEL)
    # The reference has thin light trails touching its feet. The coarser
    # opening rejects those trails while keeping the wider black foot pads.
    paws = cv.morphologyEx(trimmed, cv.MORPH_OPEN, PAW)
    paws |= cv.dilate(paws, FINE) & trimmed
    feet = cv.morphologyEx(trimmed, cv.MORPH_OPEN, FOOT)
    feet |= cv.dilate(feet, KERNEL) & trimmed
    matte = main_component(np.select([yy < 73, yy < 235, yy < 348], [matte, trimmed, paws], default=feet))
    _, labels, stats, _ = cv.connectedComponentsWithStats(1-matte)
    for i in range(1, len(stats)):
        if stats[i, cv.CC_STAT_AREA] < 80:
            matte[labels == i] = 1

    # Remove spill from the edge before interpolation, in premultiplied RGBA.
    inside = cv.erode(matte, FINE) == 1
    _, nearest = cv.distanceTransformWithLabels(np.uint8(~inside), cv.DIST_L2, 5,
                                                labelType=cv.DIST_LABEL_PIXEL)
    palette = np.zeros((int(nearest.max())+1, 3), np.uint8)
    palette[nearest[inside]] = rgb[inside]
    clean = np.where(inside[..., None], rgb, palette[nearest]).astype(np.float32)/255
    alpha = cv.GaussianBlur(matte.astype(np.float32), (5, 5), .85)
    transform = np.float32([[SCALE, 0, CENTER-CENTER_X*SCALE], [0, SCALE, FLOOR-GROUND*SCALE]])
    return cv.warpAffine(np.dstack((clean*alpha[..., None], alpha)), transform, SIZE, flags=cv.INTER_LINEAR)


def main_component(matte):
    _, labels, stats, _ = cv.connectedComponentsWithStats(matte)
    return np.uint8(labels == (1+np.argmax(stats[1:, cv.CC_STAT_AREA])))


def flow_image(frame):
    color = frame[:, :, :3]+(1-frame[:, :, 3:])*.28
    gray = cv.cvtColor(color, cv.COLOR_RGB2GRAY)
    return np.uint8(np.clip(gray*.82+frame[:, :, 3]*.18, 0, 1)*255)


def resample(frames):
    """Follow forward and backward flow; use one silhouette on disocclusion."""
    yy, xx = np.indices(SIZE, dtype=np.float32)
    grid = np.dstack((xx, yy))
    dis = cv.DISOpticalFlow_create(cv.DISOPTICAL_FLOW_PRESET_MEDIUM)
    dis.setFinestScale(0)
    total = round((len(frames)-1)*DANCE_RATE/SOURCE_RATE)+1
    last_pair = None
    for index in range(total):
        whole, phase = divmod(index*SOURCE_RATE, DANCE_RATE)
        if phase == 0 or whole >= len(frames)-1:
            yield frames[min(whole, len(frames)-1)]
            continue
        a, b = frames[whole:whole+2]
        if whole != last_pair:
            ga, gb = flow_image(a), flow_image(b)
            forward, backward = dis.calc(ga, gb, None), dis.calc(gb, ga, None)
            last_pair = whole
        t = phase/DANCE_RATE
        map_a, map_b = grid-forward*t, grid-backward*(1-t)
        map_a = grid-cv.remap(forward, map_a, None, cv.INTER_LINEAR)*t
        map_b = grid-cv.remap(backward, map_b, None, cv.INTER_LINEAR)*(1-t)
        pa, pb = cv.remap(a, map_a, None, cv.INTER_LINEAR), cv.remap(b, map_b, None, cv.INTER_LINEAR)
        # Favor the nearer fully registered pose where flow cannot match an
        # occluded limb, such as the rear paw coming into view during the spin.
        aa, ab = pa[:, :, 3:4], pb[:, :, 3:4]
        confidence = np.minimum(aa, ab)
        nearest = pa if t < .5 else pb
        blend = pa*(1-t)+pb*t
        agreement = np.clip(confidence*2, 0, 1)
        yield nearest*(1-agreement)+blend*agreement


def points(source):
    return [(CENTER+(x-CENTER_X)*SCALE, FLOOR+(y-GROUND)*SCALE) for x, y in source]


def transition(original, idle, landmarks):
    # Register the two drawings before joining them. Switch sharply between
    # mismatched fur colors and keep a single moving outer contour.
    def signed_distance(alpha):
        inside = np.uint8(alpha > .5)
        return np.clip(cv.distanceTransform(inside, cv.DIST_L2, 3) -
                       cv.distanceTransform(1-inside, cv.DIST_L2, 3), -12, 12)

    stalk = np.clip((96-np.arange(SIZE[1],dtype=np.float32))/20, 0, 1)[:, None]
    for i in range(1, HALF_SPAN+1):
        t = i/(HALF_SPAN+1)
        maps = landmark_maps(points(landmarks), LANDMARKS["idle"], t)
        a, b = [cv.remap(frame, mapping, None, cv.INTER_LINEAR)
                for frame, mapping in zip((original, idle), maps)]
        alpha_a, alpha_b = a[:, :, 3], b[:, :, 3]
        contour = (1-t)*signed_distance(alpha_a)+t*signed_distance(alpha_b)
        alpha = np.clip(.5+contour*.65, 0, 1)
        alpha = alpha*(1-stalk)+(alpha_a if t < .5 else alpha_b)*stalk
        color_a = a[:, :, :3]/np.maximum(alpha_a[..., None], .001)
        color_b = b[:, :, :3]/np.maximum(alpha_b[..., None], .001)
        conflict = np.max(np.abs(color_a-color_b), axis=2) > .18
        choice = np.where(conflict, float(t >= .5), t)
        wa, wb = alpha_a*(1-choice), alpha_b*choice
        wa = np.where((wa+wb) < .02, alpha_a, wa)
        wb = np.where((wa+wb) < .02, alpha_b, wb)
        rgb = (color_a*wa[..., None]+color_b*wb[..., None])/np.maximum((wa+wb)[..., None], .001)
        yield np.dstack((rgb*alpha[..., None], alpha))


def prepare(core, output, model, mask_cache):
    frames = decode()
    if mask_cache:
        alpha_frames = (cv.imread(str(mask_cache / f"{i:04}.png"), cv.IMREAD_GRAYSCALE) for i in range(len(frames)))
    else:
        alpha_frames = masks(frames, model)
    clean = [foreground(rgb, alpha) for rgb, alpha in zip(frames, alpha_frames)]
    assert len(clean) == len(frames)
    clean = clean[START_FRAME:]
    with zipfile.ZipFile(core) as pack:
        idle_row = next(row.split("\t") for row in pack.read("frames.tsv").decode().splitlines()
                        if row.startswith("idle\t"))
        idle = Image.new("RGBA", SIZE)
        idle.paste(Image.open(io.BytesIO(pack.read("frames/idle.png"))), tuple(map(int, idle_row[1:])))
    idle = np.asarray(idle).astype(np.float32)/255
    idle[:, :, :3] *= idle[:, :, 3:]
    meta, timeline, rigs, edges = [], [], [], []
    pending = output.with_suffix(".tmp")
    with zipfile.ZipFile(pending, "w", zipfile.ZIP_STORED) as pack:
        def save_frame(name, rgba):
            picture = image(rgba)
            bbox = picture.getbbox()
            if not bbox or bbox[0] < 2 or bbox[1] < 2 or bbox[2] > SIZE[0]-2 or bbox[3] > SIZE[1]-2:
                raise ValueError(f"Unusable dance bounds {name}: {bbox}")
            data = io.BytesIO()
            picture.crop(bbox).save(data, "PNG", compress_level=3)
            pack.writestr(f"frames/{name}.png", data.getvalue())
            meta.append(f"{name}\t{bbox[0]}\t{bbox[1]}")

        for i, frame in enumerate(resample(clean)):
            name = f"dance{i:04}"
            timeline.append(name)
            rigs.append(name+"\t170\t208\t141\t160\t200\t160\t16\t9\t0\t0")
            save_frame(name, frame)
        for name, frame, source in ((timeline[0], clean[0], FIRST), (timeline[-1], clean[-1], LAST)):
            edge = f"{name}_idle"
            edges.append(f"{edge}\t{HALF_SPAN}")
            for i, sample in enumerate(transition(frame, idle, source), 1):
                save_frame(f"{edge}_{i}", sample)
        lead = (HALF_SPAN+1)/DANCE_RATE
        length = len(timeline)/DANCE_RATE
        pack.writestr("frames.tsv", "\n".join(meta))
        pack.writestr("rig.tsv", "\n".join(rigs))
        pack.writestr("edges.tsv", "\n".join(edges))
        pack.writestr("motions.tsv", f"dance\tidle\t{lead:.9f}\t{timeline[0]}\t{length:.9f}\t{timeline[-1]}\t{lead:.9f}\tidle")
        pack.writestr("dance.tsv", "\t".join([str(DANCE_RATE), *timeline]))
    pending.replace(output)
    print(f"Prepared {len(timeline)} dance frames from {len(clean)} source frames, and {2*HALF_SPAN} transition frames")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--core", type=Path, default=ROOT / "art" / "art.pack")
    parser.add_argument("--output", type=Path, default=ROOT / "art" / "dance.pack")
    source = parser.add_mutually_exclusive_group(required=True)
    source.add_argument("--model", type=Path, help="Local isnet-general-use.onnx model")
    source.add_argument("--mask-cache", type=Path, help="Cached IS-Net masks for the fixed working crop")
    args = parser.parse_args()
    prepare(args.core, args.output, args.model, args.mask_cache)
