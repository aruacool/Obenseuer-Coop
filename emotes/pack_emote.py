"""Packs an authored clip (json) into the .emote file the mod embeds.
Usage: python pack_emote.py <clip.json> <rig.json> <out.emote>
The clip holds local bone rotations, and the hips as an offset in character space. The mod needs the hips' local
position, so the offset is turned into the space of the hips' parent and added to the rest position."""
import json, struct, sys

def qmul(a, b):
    x1,y1,z1,w1 = a; x2,y2,z2,w2 = b
    return [w1*x2+x1*w2+y1*z2-z1*y2, w1*y2-x1*z2+y1*w2+z1*x2, w1*z2+x1*y2-y1*x2+z1*w2, w1*w2-x1*x2-y1*y2-z1*z2]

def rotate(q, v):
    return qmul(qmul(q, list(v)+[0]), [-q[0],-q[1],-q[2],q[3]])[:3]

clip, rig, out = json.load(open(sys.argv[1])), json.load(open(sys.argv[2])), sys.argv[3]
bones = rig['bones']
hips = next(b for b in bones if b['name'] == clip['bones'][0])
world = [0,0,0,1]; chain = []; k = hips['parent']
while k >= 0: chain.append(bones[k]); k = bones[k]['parent']
for b in reversed(chain): world = qmul(world, b['rot'])
back = [-world[0],-world[1],-world[2],world[3]]
data = b'OCEM1' + struct.pack('<fii', clip['fps'], len(clip['frames']), len(clip['bones']))
for n in clip['bones']:
    e = n.encode(); data += bytes([len(e)]) + e
for f in clip['frames']:
    p = [r+o for r, o in zip(hips['pos'], rotate(back, f['hips']))]
    data += struct.pack('<3f', *p)
    for q in f['rot']: data += struct.pack('<4h', *[round(max(-1, min(1, v))*32767) for v in q])
open(out, 'wb').write(data)
print(out, len(data), 'bytes,', len(clip['frames']), 'frames')
