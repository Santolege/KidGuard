// KidGuard Internet Relay Server (zero-dependency Node.js)
// Передаёт зашифрованные (AES-256-CBC + HMAC-SHA256) пакеты между детским ПК и клиентами
// (Android / Windows Суперадминистратор) через интернет, не имея доступа к их содержимому.
// Запуск: node server.js   (порт по умолчанию 8080 или переменная окружения PORT)

const http = require('http');
const fs = require('fs');
const path = require('path');
const crypto = require('crypto');

const PORT = parseInt(process.env.PORT || '8080', 10);
const WEB_INDEX = path.join(__dirname, '..', 'web', 'index.html');

// deviceId -> { queue: [{ reqId, payload, resolve, timer }], pollWaiter: { res, timer } | null }
const devices = new Map();
// reqId -> { resolve, timer }
const pendingReplies = new Map();

function getDev(id) {
  let d = devices.get(id);
  if (!d) {
    d = { queue: [], pollWaiter: null };
    devices.set(id, d);
  }
  return d;
}

function sendJson(res, status, obj) {
  const body = Buffer.from(JSON.stringify(obj), 'utf8');
  res.writeHead(status, {
    'Content-Type': 'application/json; charset=utf-8',
    'Content-Length': body.length,
    'Access-Control-Allow-Origin': '*',
    'Access-Control-Allow-Methods': 'GET, POST, OPTIONS',
    'Access-Control-Allow-Headers': 'Content-Type'
  });
  res.end(body);
}

function readBody(req, maxBytes = 4 * 1024 * 1024) {
  return new Promise((resolve, reject) => {
    const chunks = [];
    let size = 0;
    req.on('data', c => {
      size += c.length;
      if (size > maxBytes) { reject(new Error('Body too large')); req.destroy(); return; }
      chunks.push(c);
    });
    req.on('end', () => resolve(Buffer.concat(chunks).toString('utf8')));
    req.on('error', reject);
  });
}

const server = http.createServer(async (req, res) => {
  try {
    if (req.method === 'OPTIONS') {
      res.writeHead(204, {
        'Access-Control-Allow-Origin': '*',
        'Access-Control-Allow-Methods': 'GET, POST, OPTIONS',
        'Access-Control-Allow-Headers': 'Content-Type'
      });
      res.end();
      return;
    }

    const url = new URL(req.url, 'http://localhost');
    const p = url.pathname;

    if (req.method === 'GET' && p === '/health') {
      return sendJson(res, 200, { ok: true, service: 'KidGuard Relay', activeDevices: devices.size });
    }

    // Мобильный веб-клиент (PWA) для Android
    if (req.method === 'GET' && (p === '/' || p === '/index.html')) {
      if (fs.existsSync(WEB_INDEX)) {
        const html = fs.readFileSync(WEB_INDEX);
        res.writeHead(200, { 'Content-Type': 'text/html; charset=utf-8', 'Content-Length': html.length });
        res.end(html);
        return;
      }
      res.writeHead(200, { 'Content-Type': 'text/plain; charset=utf-8' });
      res.end('KidGuard Relay running.');
      return;
    }

    // 1. Клиент (Android / Windows Суперадмин) отправляет зашифрованный запрос к deviceId и ждёт ответа (long-poll до 20с)
    let m = p.match(/^\/api\/relay\/([^/]+)\/request$/);
    if (req.method === 'POST' && m) {
      const deviceId = decodeURIComponent(m[1]);
      const raw = await readBody(req);
      let payload;
      try { payload = JSON.parse(raw); } catch { return sendJson(res, 400, { ok: false, error: 'Некорректный JSON' }); }

      const reqId = crypto.randomBytes(12).toString('hex');
      const dev = getDev(deviceId);

      const replyPromise = new Promise(resolve => {
        const timer = setTimeout(() => {
          pendingReplies.delete(reqId);
          dev.queue = dev.queue.filter(q => q.reqId !== reqId);
          resolve({ ok: false, error: 'Компьютер не ответил через интернет (возможно, выключен или нет сети).' });
        }, 20000);
        pendingReplies.set(reqId, { resolve, timer });
      });

      if (dev.pollWaiter) {
        const w = dev.pollWaiter;
        dev.pollWaiter = null;
        clearTimeout(w.timer);
        sendJson(w.res, 200, { ok: true, hasRequest: true, reqId, payload });
      } else {
        dev.queue.push({ reqId, payload });
      }

      const reply = await replyPromise;
      return sendJson(res, 200, reply);
    }

    // 2. Детский ПК опрашивает очередь запросов (long-poll до 25с)
    m = p.match(/^\/api\/device\/([^/]+)\/poll$/);
    if (req.method === 'GET' && m) {
      const deviceId = decodeURIComponent(m[1]);
      const dev = getDev(deviceId);
      if (dev.queue.length > 0) {
        const item = dev.queue.shift();
        return sendJson(res, 200, { ok: true, hasRequest: true, reqId: item.reqId, payload: item.payload });
      }
      if (dev.pollWaiter) {
        clearTimeout(dev.pollWaiter.timer);
        try { sendJson(dev.pollWaiter.res, 200, { ok: true, hasRequest: false }); } catch {}
        dev.pollWaiter = null;
      }
      const timer = setTimeout(() => {
        if (dev.pollWaiter && dev.pollWaiter.res === res) {
          dev.pollWaiter = null;
          sendJson(res, 200, { ok: true, hasRequest: false });
        }
      }, 25000);
      dev.pollWaiter = { res, timer };
      req.on('close', () => {
        if (dev.pollWaiter && dev.pollWaiter.res === res) {
          clearTimeout(dev.pollWaiter.timer);
          dev.pollWaiter = null;
        }
      });
      return;
    }

    // 3. Детский ПК возвращает зашифрованный ответ на reqId
    m = p.match(/^\/api\/device\/([^/]+)\/reply\/([^/]+)$/);
    if (req.method === 'POST' && m) {
      const reqId = decodeURIComponent(m[2]);
      const raw = await readBody(req);
      let replyObj;
      try { replyObj = JSON.parse(raw); } catch { return sendJson(res, 400, { ok: false, error: 'Некорректный JSON' }); }
      const waiter = pendingReplies.get(reqId);
      if (waiter) {
        pendingReplies.delete(reqId);
        clearTimeout(waiter.timer);
        waiter.resolve(replyObj);
      }
      return sendJson(res, 200, { ok: true });
    }

    sendJson(res, 404, { ok: false, error: 'Not found' });
  } catch (err) {
    sendJson(res, 500, { ok: false, error: err.message });
  }
});

server.listen(PORT, '0.0.0.0', () => {
  console.log(`KidGuard Relay Server listening on http://0.0.0.0:${PORT}`);
});
