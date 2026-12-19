const { test } = require('node:test');
const { setTimeout: delay } = require('node:timers/promises');
const { assert, request } = require('./support');

test('request waits for the body even without a referenced socket', async (t) => {
  t.mock.method(globalThis, 'fetch', async () => ({
    status: 200,
    headers: new Headers(),
    text: () => delay(50, 'ready', { ref: false }),
  }));
  assert.equal((await request('admin', '/health/ready')).body, 'ready');
});
