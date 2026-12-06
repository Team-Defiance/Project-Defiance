// Adds "extra_text" to the rifleman squad entry in both manual.json copies, preserving CRLF.
import { readFileSync, writeFileSync } from "node:fs";

const files = [
  "WebTemplate/data/manual.json",
  "DefianceWebModule/DefianceFrontend/DefianceFrontend.Client/wwwroot/data/manual.json",
];

const needle = 'day is over.",\r\n';
const add = '    "extra_text": "Can be upgraded with double M1918 BARs or dual M9 Bazooka Rocket Launchers.",\r\n';

for (const f of files) {
  const text = readFileSync(f).toString("utf8");
  if (text.includes('"extra_text":')) { console.log(f, "already authored"); continue; }
  const n = text.split(needle).length - 1;
  if (n !== 1) throw new Error(`${f}: needle found ${n} times`);
  writeFileSync(f, text.replace(needle, needle + add));
  console.log(f, "updated, size", readFileSync(f).length);
}
