// 複写した書体(fonts/app/ と app-fonts.css)が、複写したときの内容のままかを検査する。アプリの CI 用。
// sync-app-fonts.mjs が、fonts/app/ にこのファイルを複写する(手で直さない)。DesignReference を取得せずに動く。
// 使い方(アプリのリポジトリで):  node <fonts-dir>/verify-fonts.mjs
//   検査すること: woff2 の中身(SHA-256)・過不足、app-fonts.css が複写した woff2 だけを参照していること、
//                 ライセンス全文、アイコンフォント(--with-icons で入れた分)、SOURCE.json と manifest.json の対応
//   検査しないこと: DesignReference の最新と同じか(それは DesignReference 側の sync-app-fonts.mjs --check)
// 依存なし(Node 18 以上)。違えば終了コード 1。
import fs from "fs";
import path from "path";
import crypto from "crypto";
import { fileURLToPath } from "url";

const dir = path.dirname(fileURLToPath(import.meta.url));
const sha = buf => crypto.createHash("sha256").update(buf).digest("hex");
const lf = t => t.replaceAll("\r\n", "\n");
const read = p => (fs.existsSync(p) ? fs.readFileSync(p) : null);
const bad = [];

const srcBuf = read(path.join(dir, "SOURCE.json"));
const manBuf = read(path.join(dir, "manifest.json"));
if (!srcBuf || !manBuf) { console.error("SOURCE.json か manifest.json が無い(sync-app-fonts.mjs で複写し直す)"); process.exit(1); }
const source = JSON.parse(srcBuf);
const manifest = JSON.parse(manBuf);
const profile = source.profile ?? "recommended";
const icons = source.icons ?? [];

if (sha(Buffer.from(lf(manBuf.toString("utf8")))) !== source.manifestSha256) bad.push("manifest.json が、SOURCE.json の manifestSha256 と違う(手で直した、または複写の途中)");

const files = manifest.fonts
  .filter(f => !(source.withoutCode && f.group === "code"))
  .flatMap(f => f.slices.filter(s => profile === "recommended" || s.minimum).map(s => ({ name: s.file, sha256: s.sha256 })));
for (const f of files) { const b = read(path.join(dir, f.name)); if (!b) bad.push(`無い: ${f.name}`); else if (sha(b) !== f.sha256) bad.push(`内容が違う: ${f.name}`); }

const iconNames = icons.map(s => `MaterialSymbols${s[0].toUpperCase()}${s.slice(1)}.woff2`);
iconNames.forEach((n, i) => { const b = read(path.join(dir, n)); if (!b) bad.push(`無い: ${n}`); else if (sha(b) !== source.iconSha256?.[icons[i]]) bad.push(`内容が違う: ${n}`); });
for (const n of fs.readdirSync(dir)) if (n.endsWith(".woff2") && !files.some(f => f.name === n) && !iconNames.includes(n)) bad.push(`余分な woff2(複写していないはずのもの): ${n}`);

for (const l of source.licenses ?? []) if (!read(path.join(dir, "licenses", l))) bad.push(`無い: licenses/${l}`);

// CSS の url() は、複写した woff2 に解決できること。複写した woff2 は、どれかの CSS から参照されていること
const cssDir = path.resolve(dir, source.cssDir ?? "../css");
const refs = new Set();
for (const [css, expect] of [["app-fonts.css", files.map(f => f.name)], ...(icons.length ? [["app-icons.css", iconNames]] : [])]) {
  const c = read(path.join(cssDir, css));
  if (!c) { bad.push(`無い: ${path.relative(process.cwd(), path.join(cssDir, css))}`); continue; }
  const urls = [...c.toString("utf8").matchAll(/url\("([^"]+\.woff2)"\)/g)].map(m => m[1]);
  for (const u of urls) { const t = path.resolve(cssDir, u); refs.add(path.basename(t)); if (!fs.existsSync(t)) bad.push(`${css} の url() が解決できない: ${u}`); }
  for (const n of expect) if (!urls.some(u => path.basename(u) === n)) bad.push(`${css} が参照していない: ${n}`);
}

if (bad.length) { console.error("複写した書体が、複写したときの内容と一致しません:\n  " + bad.join("\n  ")); process.exit(1); }
console.log(`一致: ${files.length} 個の woff2(${profile}${source.withoutCode ? "・コード用なし" : ""}${icons.length ? "・アイコン: " + icons.join(",") : ""})+ CSS + licenses ${(source.licenses ?? []).length} 個(複写元 DesignReference ${source.designReferenceVersion} / ${String(source.commit).slice(0, 7)})`);
