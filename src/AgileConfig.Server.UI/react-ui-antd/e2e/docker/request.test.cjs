const { test } = require('node:test');
const { setTimeout: delay } = require('node:timers/promises');
const { assert, eventually, request } = require('./support');

test('request waits for the body even without a referenced socket', async (t) => {
  t.mock.method(globalThis, 'fetch', async () => ({
    status: 200,
    headers: new Headers(),
    text: () => delay(50, 'ready', { ref: false }),
  }));
  assert.equal((await request('admin', '/health/ready')).body, 'ready');
});

// fetch() never settles when docker-proxy closes the connection of a container that does not listen yet before
// the request has been read; only the request deadline ends it.
function unanswered(url, { signal }) {
  return new Promise((resolve, reject) => signal.addEventListener('abort', () => reject(signal.reason)));
}

test('eventually retries a read that a starting container leaves unanswered', async (t) => {
  const fetch = t.mock.method(globalThis, 'fetch', async () => ({
    status: 200, headers: new Headers(), text: async () => 'ready',
  }));
  fetch.mock.mockImplementationOnce(unanswered);
  const { body } = await eventually('admin ready',
    () => request('admin', '/health/ready', { timeout: 100 }), 5_000);
  assert.equal(body, 'ready');
  assert.equal(fetch.mock.callCount(), 2);
});

test('eventually does not retry a mutation whose request timed out', async (t) => {
  const fetch = t.mock.method(globalThis, 'fetch', unanswered);
  await assert.rejects(
    eventually('add app', () => request('admin', '/app/add', { method: 'POST', body: {}, timeout: 100 }), 5_000),
    { name: 'RequestTimeoutError', message: 'Timed out after 100 ms: POST admin/app/add' });
  assert.equal(fetch.mock.callCount(), 1);
});
