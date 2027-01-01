const { execFileSync, spawn } = require('child_process');
const { randomUUID } = require('crypto');
const { mkdirSync, writeFileSync } = require('fs');
const path = require('path');

// Every invocation owns its containers, volumes, image and dynamically allocated loopback ports.
process.env.E2E_PROJECT = `agileconfig-e2e-${randomUUID().slice(0, 8)}`;
const buildImage = !process.env.E2E_IMAGE;
process.env.E2E_IMAGE ||= `${process.env.E2E_PROJECT}:local`;
const { compose, composeArgs } = require('./support');
const results = path.resolve(__dirname, '../../test-results/docker');
mkdirSync(results, { recursive: true });

let child;
let interrupted = false;
for (const signal of ['SIGINT', 'SIGTERM']) {
  process.once(signal, () => {
    interrupted = true;
    child?.kill('SIGTERM');
  });
}

function run(command, args, timeout) {
  return new Promise((resolve, reject) => {
    child = spawn(command, args, { stdio: 'inherit', timeout });
    child.once('error', reject);
    child.once('exit', (code, signal) => {
      child = undefined;
      if (code !== 0 || interrupted) reject(new Error(`${command} exited with ${code ?? signal}.`));
      else resolve();
    });
  });
}

async function main() {
  try {
    console.log(`Docker E2E image: ${process.env.E2E_IMAGE} (${buildImage ? 'current source build' : 'prebuilt image'})`);
    writeFileSync(path.join(results, 'image.txt'), `${process.env.E2E_IMAGE}\n`);
    await run('docker', composeArgs(['up', buildImage ? '--build' : '--no-build', '--detach']), 1_200_000);
    await run(process.execPath, [
      '--test', '--test-concurrency=1',
      '--test-reporter=spec', '--test-reporter-destination=stdout',
      '--test-reporter=junit', `--test-reporter-destination=${path.join(results, 'results.xml')}`,
      path.join(__dirname, 'cluster.test.js'),
      path.join(__dirname, 'request.test.cjs'),
    ], 900_000);
  } finally {
    // Capture diagnostics even when startup or a scenario fails, before removing our project.
    try {
      writeFileSync(path.join(results, 'containers.txt'), compose(['ps', '--all']));
      writeFileSync(path.join(results, 'compose.log'), compose(['logs', '--no-color', '--tail', '2000']));
    } finally {
      compose(['down', '--volumes', '--remove-orphans'], { stdio: 'inherit' });
      // Do not use --rmi all: the MySQL image may be shared with another project.
      if (buildImage && execFileSync('docker', ['image', 'ls', '--quiet', process.env.E2E_IMAGE], { encoding: 'utf8' }).trim()) {
        execFileSync('docker', ['image', 'rm', process.env.E2E_IMAGE], { stdio: 'inherit', timeout: 60_000 });
      }
    }
  }
}

main().catch((error) => {
  console.error(error);
  process.exitCode = 1;
});
