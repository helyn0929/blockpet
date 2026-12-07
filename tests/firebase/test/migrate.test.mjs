// 搬遷（規格第 6 節「搬遷」＋修正 4 的保護）：在模擬器上用 tools/migrate 跑真的搬遷。
import { test, before, after, beforeEach, describe } from 'node:test';
import assert from 'node:assert/strict';
import { assertFails, assertSucceeds } from '@firebase/rules-unit-testing';
import { doc, getDoc, getDocs, setDoc, collection, serverTimestamp } from 'firebase/firestore';
import { openAdmin } from '../../../tools/migrate/lib/admin.mjs';
import { runMigration, verifyCounts, markCutover, readMigrationState, CutoverError } from '../../../tools/migrate/lib/run.mjs';
import { makeEnv, PROJECT } from './env.mjs';
import { legacyFixture } from './fixture.mjs';

let env, admin;
const fsFor = (uid) => env.authenticatedContext(uid).firestore();
const migrate = (opts = {}) => runMigration(admin, opts);

async function rtdbAll() {
  return (await admin.rtdb.ref().get()).val();
}

/** 計畫裡每個集合的文件數 vs Firestore 實際數量。 */
async function countByCollection(plan) {
  const ids = new Set(plan.docs.map((d) => d.path.split('/').at(-2)));
  const out = {};
  for (const id of ids) out[id] = (await admin.fs.collectionGroup(id).count().get()).data().count;
  return out;
}

before(async () => {
  env = await makeEnv();
  admin = openAdmin({ projectId: PROJECT });
});
after(async () => { await admin.close(); await env.cleanup(); });
beforeEach(async () => {
  await env.clearFirestore();
  await env.clearDatabase();
  await admin.rtdb.ref().set({ ...legacyFixture(), PhotoBlobs: { ROOM1: { P1: 'QUJD' } } });
});

describe('搬遷（規格第 6 節）', () => {
  test('執行搬遷 → 使用者、營地、成員、邀請碼、照片數量和舊資料一致', async () => {
    const src = legacyFixture();
    const plan = await migrate();
    assert.equal(plan.written, true);
    const v = await verifyCounts(admin, plan);
    assert.deepEqual(v.diff, {});
    // 和舊資料直接數的一樣
    const rooms = Object.values(src.Rooms);
    assert.equal(v.actual.users, Object.keys(src.Users).length);
    assert.equal(v.actual.rooms, rooms.length);
    assert.equal(v.actual.members, rooms.reduce((n, r) => n + Object.keys(r.members).length, 0));
    assert.equal(v.actual.inviteCodes, rooms.length);
    assert.equal(v.actual.photos, rooms.reduce((n, r) => n + Object.keys(r.SharedPhotos ?? {}).length, 0));
    // 成員鏡像也寫了
    assert.deepEqual((await admin.rtdb.ref('roomMembers').get()).val(),
      { ROOM1: { alice: true, bob: true }, ROOM2: { carol: true, alice: true } });
  });

  test('搬遷後 → 舊節點內容完全沒變', async () => {
    const before = await rtdbAll();
    await migrate();
    const afterAll = await rtdbAll();
    const { roomMembers, ...rest } = afterAll;
    assert.deepEqual(rest, before);
    assert.ok(roomMembers);
  });

  test('再執行一次搬遷 → 不會多出重複的資料', async () => {
    const plan = await migrate();
    const first = await countByCollection(plan);
    await migrate();
    const second = await countByCollection(plan);
    assert.deepEqual(second, first);
    const expected = {};
    for (const d of plan.docs) { const id = d.path.split('/').at(-2); expected[id] = (expected[id] ?? 0) + 1; }
    assert.deepEqual(second, expected);
  });

  test('搬遷後用舊帳號登入 → 看得到原本的營地和成員', async () => {
    await migrate();
    const me = await getDoc(doc(fsFor('alice'), 'users/alice'));
    assert.deepEqual(me.data().rooms, ['ROOM1', 'ROOM2']);
    for (const r of me.data().rooms) await assertSucceeds(getDoc(doc(fsFor('alice'), `rooms/${r}`)));
    const members = await getDocs(collection(fsFor('alice'), 'rooms/ROOM1/members'));
    assert.deepEqual(members.docs.map((d) => d.id).sort(), ['alice', 'bob']);
    await assertFails(getDoc(doc(fsFor('bob'), 'rooms/ROOM2')));
  });

  test('用舊邀請碼 → 能加入對的營地', async () => {
    await migrate();
    const inv = await getDoc(doc(fsFor('eve'), 'inviteCodes/ROOM2'));
    assert.equal(inv.data().roomId, 'ROOM2');
    await assertSucceeds(setDoc(doc(fsFor('eve'), 'rooms/ROOM2/members/eve'),
      { uid: 'eve', role: 'member', code: 'ROOM2', joinedAt: serverTimestamp() }));
    await assertSucceeds(getDoc(doc(fsFor('eve'), 'rooms/ROOM2')));
    await assertFails(getDoc(doc(fsFor('eve'), 'rooms/ROOM1')));
  });
});

describe('搬遷保護（修正 4）', () => {
  test('切換後 → 拒絕執行，什麼都不寫', async () => {
    await migrate();
    await markCutover(admin);
    const state = await readMigrationState(admin.fs);
    await admin.rtdb.ref('Users/dave').set({ nickname: 'Dave', account: 'dave@example.com' });
    await assert.rejects(migrate(), CutoverError);
    assert.equal((await admin.fs.doc('users/dave').get()).exists, false);
    assert.deepEqual((await readMigrationState(admin.fs)).lastRun, state.lastRun);
  });

  test('--dry-run → 只列出計畫，不寫', async () => {
    const plan = await migrate({ dryRun: true });
    assert.equal(plan.written, false);
    assert.ok(plan.docs.length > 0);
    assert.equal((await admin.fs.collection('users').count().get()).data().count, 0);
    assert.equal((await admin.rtdb.ref('roomMembers').get()).exists(), false);
  });

  test('沒確認（沒輸入 yes）→ 不寫', async () => {
    const plan = await migrate({ confirm: async () => false });
    assert.equal(plan.written, false);
    assert.equal((await admin.fs.collection('rooms').count().get()).data().count, 0);
  });
});
