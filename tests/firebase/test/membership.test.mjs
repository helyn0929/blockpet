// 成員鏡像（規格 4.1、第 6 節「成員鏡像」）：Firestore members ↔ Realtime Database roomMembers。
// 這裡測的是「手機照資料層的順序寫入時，兩邊的規則都允許、結果一致」。
// 手機端的 MembershipSync（C#）在第二階段做，另外有自己的單元測試。
import { test, before, after, beforeEach, describe } from 'node:test';
import assert from 'node:assert/strict';
import { assertFails, assertSucceeds } from '@firebase/rules-unit-testing';
import { doc, getDoc, setDoc, deleteDoc, serverTimestamp } from 'firebase/firestore';
import { ref, get, set, remove } from 'firebase/database';
import { makeEnv, seedFirestore, seedRtdb } from './env.mjs';

let env;
const ctx = (uid) => env.authenticatedContext(uid);

before(async () => { env = await makeEnv(); });
after(async () => { await env.cleanup(); });
beforeEach(async () => {
  await env.clearFirestore();
  await env.clearDatabase();
  await seedFirestore(env, {
    'rooms/B': { roomId: 'B', ownerUserId: 'bob' },
    'rooms/B/members/bob': { uid: 'bob', role: 'owner' },
    'inviteCodes/B': { roomId: 'B' },
  });
  await seedRtdb(env, { 'roomMembers/B/bob': true, 'Rooms/B/Chat/C1': { text: '嗨', timestamp: 1 } });
});

/** 加入：讀邀請碼 → Firestore 加成員 → Realtime Database 加鏡像（資料層 MembershipSync 的順序）。 */
async function join(uid, code) {
  const c = ctx(uid);
  const inv = await getDoc(doc(c.firestore(), `inviteCodes/${code}`));
  const roomId = inv.data().roomId;
  await setDoc(doc(c.firestore(), `rooms/${roomId}/members/${uid}`), { uid, role: 'member', code, joinedAt: serverTimestamp() });
  await set(ref(c.database(), `roomMembers/${roomId}/${uid}`), true);
  return roomId;
}

/** 離開：Realtime Database 鏡像先拿掉，再刪 Firestore 成員。 */
async function leave(uid, roomId) {
  const c = ctx(uid);
  await remove(ref(c.database(), `roomMembers/${roomId}/${uid}`));
  await deleteDoc(doc(c.firestore(), `rooms/${roomId}/members/${uid}`));
}

async function bothSides(uid, roomId) {
  let fs = false, rt = false;
  await env.withSecurityRulesDisabled(async (admin) => {
    fs = (await getDoc(doc(admin.firestore(), `rooms/${roomId}/members/${uid}`))).exists();
    rt = (await get(ref(admin.database(), `roomMembers/${roomId}/${uid}`))).val() === true;
  });
  return { fs, rt };
}

describe('成員鏡像（規格第 6 節）', () => {
  test('用邀請碼加入營地 → Firestore members 有這個人，Realtime Database roomMembers 也有', async () => {
    const roomId = await join('eve', 'B');
    assert.equal(roomId, 'B');
    assert.deepEqual(await bothSides('eve', 'B'), { fs: true, rt: true });
    await assertSucceeds(get(ref(ctx('eve').database(), 'Rooms/B/Chat')));
  });

  test('離開營地 → 兩邊都沒有，聊天也讀不到', async () => {
    await join('eve', 'B');
    await leave('eve', 'B');
    assert.deepEqual(await bothSides('eve', 'B'), { fs: false, rt: false });
    await assertFails(get(ref(ctx('eve').database(), 'Rooms/B/Chat')));
    await assertFails(getDoc(doc(ctx('eve').firestore(), 'rooms/B')));
  });

  test('兩邊不一致（只有 Firestore 有）→ 進入營地時本人可以補上 Realtime Database', async () => {
    await seedFirestore(env, { 'rooms/B/members/zoe': { uid: 'zoe', role: 'member' } });
    assert.deepEqual(await bothSides('zoe', 'B'), { fs: true, rt: false });
    await assertFails(get(ref(ctx('zoe').database(), 'Rooms/B/Chat')));
    // 進入營地：讀得到自己的 Firestore 成員文件 → 補鏡像
    await assertSucceeds(getDoc(doc(ctx('zoe').firestore(), 'rooms/B/members/zoe')));
    await assertSucceeds(set(ref(ctx('zoe').database(), 'roomMembers/B/zoe'), true));
    assert.deepEqual(await bothSides('zoe', 'B'), { fs: true, rt: true });
    await assertSucceeds(get(ref(ctx('zoe').database(), 'Rooms/B/Chat')));
  });

  test('不能幫別人寫鏡像；鏡像的值只能是 true', async () => {
    await assertFails(set(ref(ctx('eve').database(), 'roomMembers/B/zoe'), true));
    await assertFails(set(ref(ctx('eve').database(), 'roomMembers/B/eve'), 'yes'));
  });
});
