// Tiny static server for template verification: repo root, port 8123.
import fs from 'node:fs';
import path from 'node:path';
import http from 'node:http';

const ROOT = path.normalize('C:/Mod/Project-Defiance');
const MIME = { '.html': 'text/html', '.css': 'text/css', '.js': 'text/javascript', '.json': 'application/json', '.map': 'application/json' };

http.createServer((req, res) => {
  const url = decodeURIComponent(req.url.split('?')[0]);
  const file = path.join(ROOT, url === '/' ? 'WebTemplate/index.html' : url);
  const resolved = path.normalize(file);
  if (!resolved.startsWith(ROOT)) { res.writeHead(403); res.end('outside repo'); return; }
  fs.readFile(resolved, (err, buf) => {
    if (err) { res.writeHead(404); res.end('not found'); return; }
    res.writeHead(200, { 'content-type': MIME[path.extname(resolved)] ?? 'application/octet-stream', 'cache-control': 'no-store' });
    res.end(buf);
  });
}).listen(8123, () => console.log('serving repo root at http://localhost:8123'));
