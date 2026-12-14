const { before, test } = require('node:test');
const {
  assert, compose, discoverPorts, eventually, request, login, management, basic, id, ready,
  nodes, synchronized, setup, appCreate, configCreate, publish, readConfig, allRead,
  client, clients, changed, restore,
} = require('./support');

before(setup, { timeout: 180_000 });

async function seeded(prefix) {
  const app = await appCreate(prefix);
  const config = await configCreate(app, 'key', 'v1');
  await publish(app);
  return { app, config };
}

async function rejectedEverywhere(app) {
  await synchronized();
  for (const node of ['admin', 'node1', 'node2']) {
    await request(node, `/api/config/app/${app.id}?env=DEV`, { headers: basic(app), status: 403 });
    await request(node, `/api/v2/applications/${app.id}/environments/DEV/published-configurations`,
      { headers: basic(app), status: 403 });
  }
}

test('nodes: automatic registration, snapshot convergence, token authentication and ETag/304', async () => {
  const list = await synchronized();
  assert.equal(list.filter((node) => node.role === 'service').length, 2);
  assert.equal(list.find((node) => node.role === 'management').id, 'e2e-management');
  const headers = { 'X-AgileConfig-Node-Token': 'e2e-node-token' };
  await request('admin', '/nodesync/snapshot', { status: 401 });
  await request('admin', '/nodesync/snapshot', {
    headers: { 'X-AgileConfig-Node-Token': 'wrong-token' }, status: 401,
  });
  const snapshot = await request('admin', '/nodesync/snapshot', { headers });
  const etag = snapshot.headers.get('etag');
  assert.equal(etag, `"${list[0].snapshotVersion}"`);
  const unchanged = await request('admin', '/nodesync/snapshot', {
    headers: { ...headers, 'If-None-Match': etag }, status: 304,
  });
  assert.equal(unchanged.body, '');
  for (const node of ['node1', 'node2']) {
    assert.equal((await request(node, '/health/status')).body.role, 'service');
    await request(node, '/app/add', { method: 'POST', body: {}, status: 404 });
  }
});

test('applications: create/read/update, rotate secret, disable/enable and delete reach every snapshot', async () => {
  const app = await appCreate('crud');
  assert.equal((await management(`/app/get?id=${app.id}`)).name, 'crud');
  await allRead(app, {});
  const duplicate = await request('admin', '/app/add', { method: 'POST', headers: await login(), body: app });
  assert.equal(duplicate.body.success, false);
  const updated = { ...app, name: 'Updated application', group: 'updated', secret: 'rotated-secret' };
  await management('/app/edit', updated);
  const saved = await management(`/app/get?id=${app.id}`);
  assert.equal(saved.name, updated.name);
  assert.equal(saved.group, updated.group);
  await rejectedEverywhere(app);
  await allRead(updated, {});
  await management(`/app/disableorenable?id=${app.id}`, {});
  assert.equal((await management(`/app/get?id=${app.id}`)).enabled, false);
  await rejectedEverywhere(updated);
  await management(`/app/disableorenable?id=${app.id}`, {});
  await synchronized();
  await allRead(updated, {});
  await management(`/app/delete?id=${app.id}`, {});
  await request('admin', `/app/get?id=${app.id}`, { headers: await login(), status: 404 });
  await rejectedEverywhere(updated);
});

test('roles: create/read/update/delete persists names and permissions', async () => {
  const role = { id: id('role'), name: 'Reader', description: 'initial', functions: ['APP_READ'] };
  await management('/role/add', role);
  let saved = (await management('/role/list')).find((item) => item.id === role.id);
  assert.equal(saved.name, role.name);
  assert.deepEqual(saved.functions, role.functions);
  await management('/role/edit', { ...role, name: 'Config reader', description: 'changed',
    functions: ['APP_READ', 'CONFIG_READ'] });
  saved = (await management('/role/list')).find((item) => item.id === role.id);
  assert.equal(saved.name, 'Config reader');
  assert.equal(saved.description, 'changed');
  assert.deepEqual(saved.functions.sort(), ['APP_READ', 'CONFIG_READ']);
  await management(`/role/delete?id=${role.id}`, {});
  assert.ok(!(await management('/role/list')).some((item) => item.id === role.id));
});

test('users: create/read/update/delete, role assignment and denied management writes', async () => {
  const role = { id: id('reader'), name: 'Read only', functions: ['APP_READ'] };
  await management('/role/add', role);
  const user = { userName: id('user'), password: 'e2e-user-password', team: 'before', userRoleIds: [role.id] };
  await management('/user/add', user);
  const search = () => management(`/user/search?userName=${user.userName}&current=1&pageSize=20`);
  let saved = (await search())[0];
  assert.ok(saved.id);
  assert.equal(saved.team, 'before');
  assert.deepEqual(saved.userRoleIds, [role.id]);
  const userHeaders = await login(user.userName, user.password);
  await request('admin', '/app/add', {
    headers: userHeaders, method: 'POST', body: { id: id('forbidden'), name: 'Forbidden' }, status: 403,
  });
  const replacement = { id: id('replacement'), name: 'Config reader', functions: ['APP_READ', 'CONFIG_READ'] };
  await management('/role/add', replacement);
  await management('/user/edit', { ...user, id: saved.id, team: 'after', userRoleIds: [replacement.id] });
  saved = (await search())[0];
  assert.equal(saved.team, 'after');
  assert.deepEqual(saved.userRoleIds, [replacement.id]);
  await management(`/user/delete?userId=${saved.id}`, {});
  assert.equal((await search()).length, 0);
  const deletedLogin = await request('admin', '/admin/jwt/login', {
    method: 'POST', body: { userName: user.userName, password: user.password },
  });
  assert.notEqual(deletedLogin.body.status, 'ok');
  await management(`/role/delete?id=${role.id}`, {});
  await management(`/role/delete?id=${replacement.id}`, {});
});

test('configuration create: draft is invisible; publish notifies clients on all three nodes', async (t) => {
  const app = await appCreate('create');
  const probes = await clients(t, app);
  const marks = probes.map((probe) => probe.mark());
  const snapshotVersion = (await synchronized())[0].snapshotVersion;
  const config = await configCreate(app, 'key', 'v1');
  const saved = await management(`/config/get?id=${config.id}&env=DEV`);
  assert.equal(saved.value, 'v1');
  assert.ok((await management(`/config/search?appId=${app.id}&env=DEV`)).some((item) => item.id === config.id));
  await allRead(app, {});
  await Promise.all(probes.map((probe, index) => probe.quiet(marks[index])));
  assert.equal((await synchronized())[0].snapshotVersion, snapshotVersion);
  await allRead(app, {});
  await changed(probes, () => publish(app));
  await allRead(app, { key: 'v1' });
  const version = await readConfig('admin', app, { key: 'v1' });
  assert.ok(version);
  await Promise.all(probes.map((probe) => probe.heartbeat(version)));
});

test('configuration edit: draft/cancel preserve published values; publishing changes values and ETag', async (t) => {
  const { app, config } = await seeded('edit');
  const probes = await clients(t, app);
  const route = `/api/v2/applications/${app.id}/environments/DEV/published-configurations`;
  const old = await request('node1', route, { headers: basic(app) });
  const etag = old.headers.get('etag');
  assert.ok(etag);
  const marks = probes.map((probe) => probe.mark());
  const snapshotVersion = (await synchronized())[0].snapshotVersion;
  await management('/config/edit?env=DEV', { ...config, value: 'v2' });
  assert.equal((await management(`/config/get?id=${config.id}&env=DEV`)).value, 'v2');
  await allRead(app, { key: 'v1' });
  await request('node1', route, { headers: { ...basic(app), 'If-None-Match': etag }, status: 304 });
  await Promise.all(probes.map((probe, i) => probe.quiet(marks[i])));
  assert.equal((await synchronized())[0].snapshotVersion, snapshotVersion);
  await allRead(app, { key: 'v1' });
  await management(`/config/canceledit?configId=${config.id}&env=DEV`, {});
  assert.equal((await management(`/config/get?id=${config.id}&env=DEV`)).value, 'v1');
  await management('/config/edit?env=DEV', { ...config, value: 'v2' });
  await changed(probes, () => publish(app));
  await allRead(app, { key: 'v2' });
  const updated = await request('node1', route, { headers: { ...basic(app), 'If-None-Match': etag } });
  assert.notEqual(updated.headers.get('etag'), etag);
});

test('configuration delete: pending deletion leaves clients unchanged until publication', async (t) => {
  const { app, config } = await seeded('delete');
  const probes = await clients(t, app);
  const marks = probes.map((probe) => probe.mark());
  const snapshotVersion = (await synchronized())[0].snapshotVersion;
  await management(`/config/delete?id=${config.id}&env=DEV`, {});
  await allRead(app, { key: 'v1' });
  await Promise.all(probes.map((probe, i) => probe.quiet(marks[i])));
  assert.equal((await synchronized())[0].snapshotVersion, snapshotVersion);
  await allRead(app, { key: 'v1' });
  await changed(probes, () => publish(app));
  await allRead(app, {});
  assert.ok(!(await management(`/config/search?appId=${app.id}&env=DEV`)).some((item) => item.id === config.id));
});

test('releases: partial publication and rollback restore the exact client configuration', async (t) => {
  const { app, config } = await seeded('rollback');
  const originalVersion = await readConfig('admin', app, { key: 'v1' });
  const probes = await clients(t, app);
  await management('/config/edit?env=DEV', { ...config, value: 'v2' });
  await configCreate(app, 'unpublished', 'draft');
  await changed(probes, () => publish(app, 'DEV', [config.id]));
  await allRead(app, { key: 'v2' });
  const history = await management(`/config/publishhistory?appId=${app.id}&env=DEV`);
  assert.ok(history.some((entry) => entry.timelineNode.id === originalVersion));
  await changed(probes, async () => {
    await management(`/config/rollback?publishTimelineId=${originalVersion}&env=DEV`, {});
    await synchronized();
  });
  await allRead(app, { key: 'v1' });
});

test('environments and applications: publish is isolated; unrelated clients receive no reload', async (t) => {
  const app = await appCreate('environments');
  const otherApp = await appCreate('unrelated');
  const other = await client(t, 'node2', otherApp);
  const envs = ['DEV', 'TEST', 'STAGING', 'PROD'];
  for (const env of envs) {
    await configCreate(app, 'key', env, env);
    await publish(app, env);
  }
  const probes = await Promise.all(envs.map((env) => client(t, 'node1', app, env)));
  const marks = probes.map((probe) => probe.mark());
  const otherMark = other.mark();
  const dev = (await management(`/config/search?appId=${app.id}&env=DEV`))[0];
  await management('/config/edit?env=DEV', { ...dev, value: 'updated-DEV' });
  await changed([probes[0]], () => publish(app));
  for (const env of envs) await allRead(app, { key: env === 'DEV' ? 'updated-DEV' : env }, env);
  await Promise.all(probes.slice(1).map((probe, i) => probe.quiet(marks[i + 1])));
  await other.quiet(otherMark);
  await allRead(otherApp, {});
});

test('inheritance: parent updates propagate and a child override survives subsequent parent changes', async (t) => {
  const { app: parent, config } = await seeded('parent');
  const child = await appCreate('child', { inheritanced: false, inheritancedApps: [parent.id] });
  await allRead(child, { key: 'v1' });
  const probes = await clients(t, child);
  await management('/config/edit?env=DEV', { ...config, value: 'parent-v2' });
  await changed(probes, () => publish(parent));
  await allRead(child, { key: 'parent-v2' });
  await configCreate(child, 'key', 'child-value');
  await changed(probes, () => publish(child));
  await management('/config/edit?env=DEV', { ...config, value: 'parent-v3' });
  await publish(parent);
  await allRead(child, { key: 'child-value' });
  await allRead(parent, { key: 'parent-v3' });
});

test('management registry: create/read/remove a manual service and replicate the list', async () => {
  const app = await appCreate('registry-reader');
  const service = { serviceId: id('manual'), serviceName: 'Manual E2E', ip: '127.0.0.1',
    port: 8080, heartBeatMode: 'none', metaData: '["v1"]' };
  await management('/service/add', service);
  const saved = (await management(`/service/search?serviceId=${service.serviceId}`))[0];
  assert.equal(saved.serviceName, service.serviceName);
  assert.equal(saved.port, 8080);
  await eventually('manual service replicated to both nodes', async () => {
    for (const node of ['node1', 'node2']) {
      const { body } = await request(node, '/api/v2/service-instances', { headers: basic(app) });
      assert.ok(body.some((item) => item.id === saved.id));
    }
  });
  await management(`/service/remove?id=${saved.id}`, {});
  assert.equal((await management(`/service/search?serviceId=${service.serviceId}`)).length, 0);
  await eventually('manual service removed from both replicas', async () => {
    for (const node of ['node1', 'node2']) {
      const { body } = await request(node, '/api/v2/service-instances', { headers: basic(app) });
      assert.ok(!body.some((item) => item.id === saved.id));
    }
  });
});

test('registry forwarding: register/update/heartbeat/delete through service nodes and invalidate replicas', async () => {
  const app = await appCreate('registry-api');
  const headers = basic(app);
  const route = '/api/v2/service-instances';
  const body = { serviceId: id('auto'), serviceName: 'Automatic E2E', ip: '127.0.0.1',
    port: 8081, heartBeatMode: 'client', metaData: ['v1'] };
  const created = await request('node1', route, { headers, body, method: 'POST', status: 201 });
  const resource = `${route}/${created.body.id}`;
  assert.ok(created.headers.get('location').includes(resource));
  await eventually('registration replicated', async () => {
    for (const node of ['admin', 'node1', 'node2']) {
      assert.ok((await request(node, route, { headers })).body.some((s) => s.id === created.body.id));
    }
  });
  const oldTag = (await request('node2', route, { headers })).headers.get('etag');
  await request('node2', route, { headers: { ...headers, 'If-None-Match': oldTag }, status: 304 });
  const updated = await request('node2', route, { headers, body: { ...body, port: 9090, metaData: ['v2'] }, method: 'POST' });
  assert.equal(updated.body.id, created.body.id);
  assert.equal((await request('admin', resource, { headers })).body.port, 9090);
  await eventually('updated metadata replicated', async () => {
    for (const node of ['node1', 'node2']) {
      const result = await request(node, route, { headers });
      const item = result.body.find((s) => s.id === created.body.id);
      assert.equal(item?.port, 9090);
      assert.deepEqual(item.metaData, ['v2']);
      assert.notEqual(result.headers.get('etag'), oldTag);
    }
  });
  const heartbeat = await request('node1', `${resource}/heartbeat`, { headers, method: 'PUT' });
  assert.equal(heartbeat.body.id, created.body.id);
  assert.ok(heartbeat.body.servicesVersion);
  await request('node2', resource, { headers, method: 'DELETE', status: 204 });
  await request('admin', resource, { headers, status: 404 });
  await request('node1', `${resource}/heartbeat`, { headers, method: 'PUT', status: 404 });
  await eventually('deregistration replicated', async () => {
    for (const node of ['node1', 'node2']) {
      assert.ok(!(await request(node, route, { headers })).body.some((s) => s.id === created.body.id));
    }
  });
});

test('client management: list clients across nodes, targeted reload and offline command', async (t) => {
  const { app } = await seeded('client-admin');
  const probes = await clients(t, app);
  const list = await management(`/report/searchservernodeclients?appId=${app.id}&current=1&pageSize=20`);
  assert.equal(list.length, 3);
  assert.equal(new Set(list.map((item) => item.address)).size, 3);
  assert.deepEqual(list.map((item) => item.name).sort(), probes.map((probe) => probe.name).sort());
  const targetProbe = probes[1];
  const target = list.find((item) => item.name === targetProbe.name);
  assert.notEqual(target.address, 'e2e-management');
  const query = `nodeId=${target.address}&clientId=${target.id}`;
  const marks = probes.map((probe) => probe.mark());
  await management(`/remoteserverproxy/client_reload?${query}`, {});
  await targetProbe.action(marks[1]);
  await Promise.all([probes[0].quiet(marks[0]), probes[2].quiet(marks[2])]);
  const offlineMark = targetProbe.mark();
  await management(`/remoteserverproxy/client_offline?${query}`, {});
  await targetProbe.action(offlineMark, 'offline');
  // The protocol instructs the SDK to disconnect; the probe explicitly honours that command.
  targetProbe.socket.close();
  await targetProbe.closed();
  await eventually('offline client removed from directory', async () => {
    const remaining = await management(`/report/searchservernodeclients?appId=${app.id}&current=1&pageSize=20`);
    assert.equal(remaining.length, 2);
    assert.ok(!remaining.some((item) => item.id === target.id));
  });
});

test('graceful service shutdown: disconnect client, disappear from directory, catch up missed publish on restart', async (t) => {
  const { app, config } = await seeded('restart');
  const before = await nodes();
  const probe = await client(t, 'node1', app);
  try {
    compose(['stop', '--timeout', '10', 'node1']);
    await probe.closed();
    const remaining = await eventually('stopped node disappears', async () => {
      const list = await nodes();
      assert.equal(list.length, 2);
      return list;
    });
    const missing = before.find((item) => !remaining.some((node) => node.id === item.id));
    assert.equal(missing.role, 'service');
    await management('/config/edit?env=DEV', { ...config, value: 'while-offline' });
    await management('/config/publish?env=DEV', { appId: app.id, ids: [], log: 'While node1 is down' });
    await eventually('remaining node receives publish', () => readConfig('node2', app, { key: 'while-offline' }));
    compose(['start', 'node1']);
    discoverPorts();
    await ready('node1');
    const after = await synchronized();
    assert.deepEqual(after.map((node) => node.id).sort(), before.map((node) => node.id).sort());
    assert.notEqual(after.find((node) => node.id === missing.id).connectedAt, missing.connectedAt);
    await allRead(app, { key: 'while-offline' });
    const reconnected = await client(t, 'node1', app);
    await management('/config/edit?env=DEV', { ...config, value: 'after-restart' });
    await changed([reconnected], () => publish(app));
    await allRead(app, { key: 'after-restart' });
  } finally { await restore(); }
});

test('service crash: client disconnects, another node stays connected and accepts explicit failover', async (t) => {
  const { app, config } = await seeded('failover');
  const affected = await client(t, 'node1', app);
  const survivor = await client(t, 'node2', app);
  try {
    compose(['kill', '--signal', 'SIGKILL', 'node1']);
    await affected.closed();
    await assert.rejects(request('node1', `/api/config/app/${app.id}`, { headers: basic(app) }),
      (error) => error instanceof TypeError && error.message === 'fetch failed');
    await survivor.heartbeat(await readConfig('node2', app, { key: 'v1' }));
    const failover = await client(t, 'node2', app);
    await changed([survivor, failover], async () => {
      await management('/config/edit?env=DEV', { ...config, value: 'surviving-node' });
      await management('/config/publish?env=DEV', { appId: app.id, ids: [], log: 'After crash' });
    });
    await readConfig('node2', app, { key: 'surviving-node' });
    compose(['start', 'node1']);
    discoverPorts();
    await ready('node1');
    await synchronized();
    await allRead(app, { key: 'surviving-node' });
  } finally { await restore(); }
});

test('upstream outage: existing clients keep reading; recreated service loads persisted snapshot and identity', async (t) => {
  const { app, config } = await seeded('disk');
  const originalIds = (await nodes()).map((node) => node.id).sort();
  const probe = await client(t, 'node1', app);
  try {
    compose(['stop', '--timeout', '10', 'admin']);
    await readConfig('node1', app, { key: 'v1' });
    await probe.heartbeat(await readConfig('node1', app, { key: 'v1' }));
    // Recreate, not just restart: only the mounted snapshot volume survives.
    compose(['up', '--detach', '--no-deps', '--no-build', '--force-recreate', 'node2']);
    discoverPorts(['node2']);
    await ready('node2');
    await readConfig('node2', app, { key: 'v1' });
    const coldClient = await client(t, 'node2', app);
    await coldClient.heartbeat(await readConfig('node2', app, { key: 'v1' }));
    await restore();
    assert.deepEqual((await nodes()).map((node) => node.id).sort(), originalIds);
    await changed([probe, coldClient], async () => {
      await management('/config/edit?env=DEV', { ...config, value: 'upstream-restored' });
      await publish(app);
    });
    await allRead(app, { key: 'upstream-restored' });
  } finally { await restore(); }
});

test('management restart: MySQL data persists, nodes re-register and connected clients receive subsequent publishes', async (t) => {
  const { app, config } = await seeded('admin-restart');
  const probes = await Promise.all(['node1', 'node2'].map((node) => client(t, node, app)));
  const originalIds = (await nodes()).map((node) => node.id).sort();
  try {
    compose(['restart', '--timeout', '10', 'admin']);
    discoverPorts();
    await ready('admin');
    await synchronized();
    assert.deepEqual((await nodes()).map((node) => node.id).sort(), originalIds);
    assert.equal((await management(`/app/get?id=${app.id}`)).name, app.name);
    assert.equal((await management(`/config/get?id=${config.id}&env=DEV`)).value, 'v1');
    await allRead(app, { key: 'v1' });
    await changed(probes, async () => {
      await management('/config/edit?env=DEV', { ...config, value: 'after-admin-restart' });
      await publish(app);
    });
    await allRead(app, { key: 'after-admin-restart' });
  } finally { await restore(); }
});
