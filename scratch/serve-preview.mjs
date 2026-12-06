// Static preview server for the published Blazor WASM app.
// Serves publish/Project-Defiance/wwwroot under the /Project-Defiance/ base path,
// with SPA fallback to index.html for extension-less routes (Blazor client routing).
import { createServer } from 'node:http';
import { readFile } from 'node:fs/promises';
import { join } from 'node:path';

const ROOT = join(process.cwd(), 'publish', 'Project-Defiance', 'wwwroot');
const BASE = '/Project-Defiance/';
const PORT = 8123;

const MIME = {
  '.html': 'text/html; charset=utf-8',
  '.css': 'text/css; charset=utf-8',
  '.js': 'text/javascript; charset=utf-8',
  '.json': 'application/json; charset=utf-8',
  '.wasm': 'application/wasm',
  '.png': 'image/png',
  '.svg': 'image/svg+xml',
  '.map': 'application/json',
  '.dat': 'application/octet-stream',
  '.pdb': 'application/octet-stream',
  '.br': 'application/octet-stream',
  '.gz': 'application/octet-stream',
};

createServer(async (req, res) => {
  const url = new URL(req.url, 'http://localhost');
  let path = decodeURIComponent(url.pathname);
  if (path === '/' || path === '/Project-Defiance' || path === BASE) path = BASE + 'index.html';
  if (path.startsWith(BASE)) path = path.slice(BASE.length);
  if (!path || path.endsWith('/')) path += 'index.html';

  const file = join(ROOT, path);
  if (!file.startsWith(ROOT)) { res.writeHead(403); res.end('forbidden'); return; }

  try {
    const body = await readFile(file);
    res.writeHead(200, { 'Content-Type': MIME[path.slice(path.lastIndexOf('.')).toLowerCase()] || 'application/octet-stream' });
    res.end(body);
  } catch {
    // Client-routing fallback: extension-less paths get the app shell.
    if (!path.includes('.')) {
      const shell = await readFile(join(ROOT, 'index.html'));
      res.writeHead(200, { 'Content-Type': MIME['.html'] });
      res.end(shell);
      return;
    }
    res.writeHead(404, { 'Content-Type': 'text/plain' });
    res.end('not found: ' + url.pathname);
  }
}).listen(PORT, () => console.log(`preview: http://localhost:${PORT}${BASE}`));
