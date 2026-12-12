import assert from 'node:assert/strict';
import { createWorkerClient } from '../DRNumber.Playground/wwwroot/worker-client.mjs';

const workers = [];
const versions = [];
const engine = createWorkerClient(() => {
    const fake = {
        terminate() { this.stopped = true; },
        postMessage(message) { this.request = message; },
        send(data) { this.onmessage({ data }); }
    };
    workers.push(fake);
    return fake;
}, version => versions.push(version), { startupMs: 25, computationMs: 25 });

const result = engine.calculate({ first: '1/3' });
await assert.rejects(engine.calculate({ first: '1/7' }), /already running/);
const initial = workers.at(-1);
initial.send({ version: 'candidate' });
initial.send({ id: 100, result: 'wrong id' });
initial.send({ id: initial.request.id, result: '1/3' });
assert.equal(await result, '1/3');
assert.deepEqual(versions, ['candidate']);

const cancelled = assert.rejects(engine.calculate({ first: '2' }), /cancelled/);
engine.cancel();
assert(initial.stopped);
await cancelled;
const restarted = engine.calculate({ first: '3' });
const replacement = workers.at(-1);
initial.send({ version: 'stale version' });
initial.send({ id: initial.request.id, result: 'stale result' });
replacement.send({ version: 'replacement' });
replacement.send({ id: replacement.request.id, result: '3' });
assert.equal(await restarted, '3');
assert.deepEqual(versions, ['candidate', 'replacement']);

await assert.rejects(engine.calculate({ first: '4' }), /calculation exceeded/);
assert(replacement.stopped);
await assert.rejects(engine.calculate({ first: '5' }), /startup deadline/);
assert(workers.at(-1).stopped);
const crashing = assert.rejects(engine.calculate({ first: '6' }), /worker failed/);
workers.at(-1).onerror({ preventDefault() {} });
await crashing;
assert(workers.at(-1).stopped);

const unreadable = assert.rejects(engine.calculate({ first: '7' }), /unreadable/);
workers.at(-1).onmessageerror();
await unreadable;
assert(workers.at(-1).stopped);
console.log('PASS worker single-flight, cancellation, stale replies, failure, deadlines and restart');
