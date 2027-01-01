const assert = require('node:assert/strict');
const { execFileSync } = require('child_process');
const { randomUUID } = require('crypto');
const { setTimeout: delay } = require('timers/promises');
const path = require('path');
const WebSocket = require('ws');

function composeArgs(args) {
  assert.match(process.env.E2E_PROJECT ?? '', /^agileconfig-e2e-[a-f0-9]{8}$/);
  return ['compose', '--project-name', process.env.E2E_PROJECT,
    '-f', path.join(__dirname, 'docker-compose.yml'), ...args];
}

function compose(args, options = {}) {
  return execFileSync('docker', composeArgs(args), {
    encoding: 'utf8', timeout: 180_000, maxBuffer: 16 * 1024 * 1024, ...options,
  });
}

const urls = {};
function discoverPorts(names = ['admin', 'node1', 'node2']) {
  for (const name of names) {
    const address = compose(['port', name, '5000']).trim();
    assert.match(address, /^127\.0\.0\.1:\d+$/);
    urls[name] = `http://${address}`;
  }
}

class RequestTimeoutError extends Error {
  constructor(method, node, route, timeout) {
    super(`Timed out after ${timeout} ms: ${method} ${node}${route}`);
    this.name = 'RequestTimeoutError';
    this.method = method;
  }
}

const readOnlyMethods = new Set(['GET', 'HEAD']);

function retryable(error) {
  return error instanceof assert.AssertionError ||
    (error instanceof TypeError && error.message === 'fetch failed') ||
    (error instanceof RequestTimeoutError && readOnlyMethods.has(error.method));
}

async function eventually(label, check, timeout = 60_000) {
  const deadline = Date.now() + timeout;
  let lastError;
  do {
    try {
      return await check();
    } catch (error) {
      // Only observations are retried, never mutations. Include the last failure in diagnostics.
      if (!retryable(error)) throw error;
      lastError = error;
    }
    await delay(250);
  } while (Date.now() < deadline);
  throw new Error(`Timed out: ${label}`, { cause: lastError });
}

async function request(node, route, { method = 'GET', headers = {}, body, status = 200, timeout = 10_000 } = {}) {
  // AbortSignal.timeout() uses an unref'ed timer. Keep node:test alive through the body read.
  // The deadline also ends requests that never settle: while a container does not listen yet, docker-proxy
  // accepts the connection and closes it, and fetch() waits forever if that happens before the request is read.
  const controller = new AbortController();
  const timer = setTimeout(() => {
    controller.abort(new RequestTimeoutError(method, node, route, timeout));
  }, timeout);
  try {
    const response = await fetch(`${urls[node]}${route}`, {
      method,
      headers: { ...headers, ...(body === undefined ? {} : { 'Content-Type': 'application/json' }) },
      body: body === undefined ? undefined : JSON.stringify(body),
      signal: controller.signal,
    });
    const text = await response.text();
    assert.equal(response.status, status, `${method} ${node}${route}: ${text.slice(0, 500)}`);
    return {
      headers: response.headers,
      body: text && response.headers.get('content-type')?.includes('json') ? JSON.parse(text) : text,
    };
  } finally {
    clearTimeout(timer);
  }
}

let adminHeaders;
async function login(userName = 'admin', password = 'e2e-admin-password') {
  const { body } = await request('admin', '/admin/jwt/login', { method: 'POST', body: { userName, password } });
  assert.equal(body.status, 'ok', 'Login must succeed');
  assert.ok(body.token);
  return { Authorization: `Bearer ${body.token}` };
}

async function management(route, body, headers = adminHeaders) {
  const result = await request('admin', route, {
    method: body === undefined ? 'GET' : 'POST', headers, body,
  });
  assert.equal(result.body.success, true, `${route}: ${JSON.stringify(result.body)}`);
  return result.body.data;
}

const basic = (app) => ({ Authorization: `Basic ${Buffer.from(`${app.id}:${app.secret}`).toString('base64')}` });
const id = (prefix) => `${prefix}-${randomUUID().slice(0, 8)}`;

async function ready(node) {
  await eventually(`${node} ready`, () => request(node, '/health/ready'), 120_000);
  if (node === 'admin') {
    await eventually('management database available', async () => {
      assert.equal((await request(node, '/health/status')).body.database, 'available');
    }, 120_000);
  }
}

async function nodes() {
  return management('/servernode/all');
}

async function synchronized() {
  return eventually('both registered service nodes have the management snapshot', async () => {
    const list = await nodes();
    assert.equal(list.length, 3);
    assert.equal(new Set(list.map((item) => item.id)).size, 3);
    const admin = list.find((item) => item.role === 'management');
    assert.ok(admin?.snapshotVersion);
    for (const node of list) {
      assert.equal(node.online, true);
      assert.equal(node.snapshotVersion, admin.snapshotVersion);
    }
    return list;
  });
}

async function setup() {
  discoverPorts();
  await Promise.all(['admin', 'node1', 'node2'].map(ready));
  adminHeaders = await login();
  await synchronized();
}

async function appCreate(prefix = 'app', extra = {}) {
  const app = { id: id(prefix), name: prefix, group: 'e2e', secret: 'e2e-app-secret',
    enabled: true, inheritanced: true, inheritancedApps: [], ...extra };
  await management('/app/add', app);
  await synchronized();
  return app;
}

async function configCreate(app, key, value, env = 'DEV') {
  const config = { appId: app.id, key, value, group: '', description: 'Docker E2E' };
  const created = await management(`/config/add?env=${env}`, config);
  assert.ok(created.id);
  return { ...config, id: created.id };
}

async function publish(app, env = 'DEV', ids = []) {
  await management(`/config/publish?env=${env}`, { appId: app.id, ids, log: 'Docker E2E' });
  await synchronized();
}

function values(items) {
  assert.ok(Array.isArray(items), 'Configuration response must be an array');
  return Object.fromEntries(items.map((item) => [item.group ? `${item.group}:${item.key}` : item.key, item.value]));
}

async function readConfig(node, app, expected, env = 'DEV') {
  const headers = basic(app);
  const legacy = await request(node, `/api/config/app/${app.id}?env=${env}`, { headers });
  const modern = await request(node, `/api/v2/applications/${app.id}/environments/${env}/published-configurations`, { headers });
  assert.deepEqual(values(legacy.body), expected, `${node} legacy ${env} values`);
  assert.deepEqual(values(modern.body), expected, `${node} v2 ${env} values`);
  return legacy.headers.get('publish-time-line-id');
}

async function allRead(app, expected, env = 'DEV') {
  await Promise.all(['admin', 'node1', 'node2'].map((node) => readConfig(node, app, expected, env)));
}

async function client(t, node, app, env = 'DEV') {
  const name = id('probe');
  const socket = new WebSocket(`${urls[node].replace('http', 'ws')}/ws?client_name=${name}`, {
    headers: { ...basic(app), appid: app.id, env, 'client-v': '1.8.0' },
    handshakeTimeout: 10_000,
  });
  const messages = [];
  const errors = [];
  socket.on('message', (data) => {
    try { messages.push(JSON.parse(data.toString())); } catch (error) { errors.push(error); }
  });
  socket.on('error', (error) => errors.push(error));
  t.after(() => socket.terminate());
  await new Promise((resolve, reject) => {
    socket.once('open', resolve);
    socket.once('error', reject);
  });
  return {
    name, socket, messages,
    mark: () => messages.length,
    async action(after, action = 'reload', module = 'c') {
      return eventually(`${node} ${env} WebSocket ${module}:${action}`, () => {
        assert.equal(errors.length, 0, errors.map(String).join('\n'));
        const message = messages.slice(after).find((m) => m.Module === module && m.Action === action);
        assert.ok(message);
        return message;
      });
    },
    async quiet(after, milliseconds = 2500) {
      await delay(milliseconds);
      assert.equal(errors.length, 0, errors.map(String).join('\n'));
      assert.equal(socket.readyState, WebSocket.OPEN, 'Unaffected client must stay connected');
      assert.equal(messages.slice(after).filter((m) => m.Module === 'c' && m.Action === 'reload').length, 0);
    },
    async closed() {
      await eventually(`${node} client disconnected`, () => assert.equal(socket.readyState, WebSocket.CLOSED));
    },
    async heartbeat(expectedVersion) {
      const mark = messages.length;
      socket.send('c:ping');
      assert.equal((await this.action(mark, 'ping')).Data, expectedVersion);
    },
  };
}

async function clients(t, app, env = 'DEV') {
  return Promise.all(['admin', 'node1', 'node2'].map((node) => client(t, node, app, env)));
}

async function changed(probes, operation) {
  const marks = probes.map((probe) => probe.mark());
  await operation();
  await Promise.all(probes.map((probe, index) => probe.action(marks[index])));
}

async function restore() {
  compose(['up', '--detach', '--no-build'], { stdio: 'inherit' });
  discoverPorts();
  await Promise.all(['admin', 'node1', 'node2'].map(ready));
  adminHeaders = await login();
  await synchronized();
}

module.exports = { assert, compose, composeArgs, urls, discoverPorts, eventually, request, login, management,
  basic, id, ready, nodes, synchronized, setup, appCreate, configCreate, publish, readConfig, allRead,
  client, clients, changed, restore };
