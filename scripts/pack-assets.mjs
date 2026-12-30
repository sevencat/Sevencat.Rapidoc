// 把 src/SevenCat.RapiDoc/assets 下的 rapidoc 文件打包为 gzip 并放到 assets-packed/，由 csproj 内嵌进程序集。
// 用法：node scripts/pack-assets.mjs          重新生成
//       node scripts/pack-assets.mjs --check  只检查，过期则退出码 1
import fs from "node:fs";
import path from "node:path";
import zlib from "node:zlib";
import { fileURLToPath } from "node:url";

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "..");
const src = path.join(root, "src", "SevenCat.RapiDoc", "assets");
const out = path.join(root, "src", "SevenCat.RapiDoc", "assets-packed");
const check = process.argv.includes("--check");

function list(dir, base = "") {
  const result = [];
  for (const entry of fs.readdirSync(dir, { withFileTypes: true })) {
    const rel = base ? `${base}/${entry.name}` : entry.name;
    if (entry.isDirectory()) result.push(...list(path.join(dir, entry.name), rel));
    else if (entry.isFile()) result.push(rel);
  }
  return result.sort();
}

function gunzipOrNull(file) {
  try {
    return zlib.gunzipSync(fs.readFileSync(file));
  } catch {
    return null;
  }
}

const files = list(src);
const problems = [];
for (const rel of files) {
  const raw = fs.readFileSync(path.join(src, rel));
  const to = path.join(out, rel + ".gz");
  const current = fs.existsSync(to) ? gunzipOrNull(to) : null;
  if (current && current.equals(raw)) continue;
  problems.push(`过期：${to}`);
  if (!check) {
    fs.mkdirSync(path.dirname(to), { recursive: true });
    fs.writeFileSync(to, zlib.gzipSync(raw, { level: 9 }));
  }
}
for (const rel of list(out)) {
  const name = rel.replace(/\.gz$/, "");
  if (files.includes(name)) continue;
  problems.push(`多余：${path.join(out, rel)}`);
  if (!check) fs.rmSync(path.join(out, rel));
}

if (check && problems.length > 0) {
  console.error(problems.join("\n"));
  console.error("assets-packed 与 assets 不一致，请执行：npm run pack-assets");
  process.exit(1);
}
console.log(`${files.length} 个文件已打包到 ${out}${problems.length ? `（更新 ${problems.length} 处）` : ""}`);
