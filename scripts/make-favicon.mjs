// Writes src/Scraper.Client/public/favicon.svg and favicon.ico (16, 32, 48 px PNG images inside one .ico): the app logo,
// a teal rounded square with a lightning bolt. No dependencies: the bitmap is drawn here with 6x supersampling.
//   node scripts/make-favicon.mjs
import { writeFileSync, mkdirSync } from 'node:fs';
import { deflateSync } from 'node:zlib';

const dir = 'src/Scraper.Client/public';
mkdirSync(dir, { recursive: true });
const BG = [0x2d, 0xd4, 0xbf], FG = [0x0b, 0x2f, 0x2c];
const BOLT = [[13, 2], [3, 14], [12, 14], [11, 22], [21, 10], [12, 10]]; // 24 x 24 grid
const RADIUS = 0.24;

writeFileSync(`${dir}/favicon.svg`, `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 24 24"><rect width="24" height="24" rx="${(RADIUS * 24).toFixed(1)}" fill="#2dd4bf"/><polygon points="${BOLT.map((p) => p.join(',')).join(' ')}" fill="#0b2f2c" transform="translate(2.4 2.4) scale(0.8)"/></svg>\n`);

const inRound = (x, y) => { // x, y in 0..1
  const r = RADIUS, cx = Math.min(Math.max(x, r), 1 - r), cy = Math.min(Math.max(y, r), 1 - r);
  return (x - cx) ** 2 + (y - cy) ** 2 <= r * r;
};
const inBolt = (x, y) => { // x, y in 0..1, bolt drawn in the inner 80 %
  const px = (x - 0.1) / 0.8 * 24, py = (y - 0.1) / 0.8 * 24;
  let inside = false;
  for (let i = 0, j = BOLT.length - 1; i < BOLT.length; j = i++) {
    const [xi, yi] = BOLT[i], [xj, yj] = BOLT[j];
    if ((yi > py) !== (yj > py) && px < ((xj - xi) * (py - yi)) / (yj - yi) + xi) inside = !inside;
  }
  return inside;
};

function render(size) {
  const S = 6, rgba = Buffer.alloc(size * size * 4);
  for (let y = 0; y < size; y++) for (let x = 0; x < size; x++) {
    let a = 0, r = 0, g = 0, b = 0;
    for (let sy = 0; sy < S; sy++) for (let sx = 0; sx < S; sx++) {
      const u = (x + (sx + 0.5) / S) / size, v = (y + (sy + 0.5) / S) / size;
      if (!inRound(u, v)) continue;
      const c = inBolt(u, v) ? FG : BG;
      a++; r += c[0]; g += c[1]; b += c[2];
    }
    const o = (y * size + x) * 4;
    if (a) { rgba[o] = Math.round(r / a); rgba[o + 1] = Math.round(g / a); rgba[o + 2] = Math.round(b / a); }
    rgba[o + 3] = Math.round((a / (S * S)) * 255);
  }
  return rgba;
}

const crcTable = Array.from({ length: 256 }, (_, n) => { let c = n; for (let k = 0; k < 8; k++) c = c & 1 ? 0xedb88320 ^ (c >>> 1) : c >>> 1; return c >>> 0; });
const crc = (buf) => { let c = 0xffffffff; for (const byte of buf) c = crcTable[(c ^ byte) & 255] ^ (c >>> 8); return (c ^ 0xffffffff) >>> 0; };
const chunk = (type, data) => { const t = Buffer.from(type), len = Buffer.alloc(4), cr = Buffer.alloc(4); len.writeUInt32BE(data.length); cr.writeUInt32BE(crc(Buffer.concat([t, data]))); return Buffer.concat([len, t, data, cr]); };
function png(size) {
  const rgba = render(size), raw = Buffer.alloc((size * 4 + 1) * size);
  for (let y = 0; y < size; y++) { raw[y * (size * 4 + 1)] = 0; rgba.copy(raw, y * (size * 4 + 1) + 1, y * size * 4, (y + 1) * size * 4); }
  const ihdr = Buffer.alloc(13); ihdr.writeUInt32BE(size, 0); ihdr.writeUInt32BE(size, 4); ihdr[8] = 8; ihdr[9] = 6;
  return Buffer.concat([Buffer.from([137, 80, 78, 71, 13, 10, 26, 10]), chunk('IHDR', ihdr), chunk('IDAT', deflateSync(raw, { level: 9 })), chunk('IEND', Buffer.alloc(0))]);
}

const sizes = [16, 32, 48], images = sizes.map(png);
const head = Buffer.alloc(6); head.writeUInt16LE(1, 2); head.writeUInt16LE(sizes.length, 4);
let offset = 6 + 16 * sizes.length;
const entries = sizes.map((s, i) => { const e = Buffer.alloc(16); e[0] = s; e[1] = s; e.writeUInt16LE(1, 4); e.writeUInt16LE(32, 6); e.writeUInt32LE(images[i].length, 8); e.writeUInt32LE(offset, 12); offset += images[i].length; return e; });
writeFileSync(`${dir}/favicon.ico`, Buffer.concat([head, ...entries, ...images]));
console.log('wrote favicon.svg and favicon.ico in', dir);
