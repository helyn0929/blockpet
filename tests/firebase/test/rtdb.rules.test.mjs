// 切換後的 Realtime Database 規則（firebase/database.cutover.rules.json）
// 規格第 6 節「權限」（聊天）＋修正 5（舊節點唯讀）。成員資格看 roomMembers（成員鏡像）。
import { test, before, after, beforeEach, describe } from 'node:test';
import { assertFails, assertSucceeds } from '@firebase/rules-unit-testing';
import { ref, get, set, remove, push } from 'firebase/database';
import { makeEnv, seedRtdb } from './env.mjs';

let env;
const db = (uid) => (uid ? env.authenticatedContext(uid) : env.unauthenticatedContext()).database();

before(async () => { env = await makeEnv(); });
after(async () => { await env.cleanup(); });
beforeEach(async () => {
  await env.clearDatabase();
  await seedRtdb(env, {
    'roomMembers/B/bob': true,
    'roomMembers/A/alice': true,
    'Rooms/B/Chat/C1': { senderUid: 'bob', text: '嗨', timestamp: 1 },
    'Rooms/B/members/bob': true,
    'Rooms/B/members/olduser': true, // 舊的成員名單（切換後不再更新）
    'Rooms/B/meta': { name: '同學營地' },
    'Rooms/B/petState': { hearts: 5 },
    'Rooms/B/postcards/PC1': { from: 'A' },
    'PhotoBlobs/B/P1': 'QUJD',
    'Users/bob': { nickname: 'Bob', account: 'bob@example.com' },
    'CampCodes/K7P2QX': 'B',
    'CampProfiles/B': { name: '同學營地' },
    'CampFriendView/B/layout': { scene: 'forest' },
  });
});

describe('權限（規格第 6 節）', () => {
  test('非成員讀取某營地聊天 → 拒絕', async () => {
    await assertFails(get(ref(db('eve'), 'Rooms/B/Chat')));
    await assertFails(get(ref(db('alice'), 'Rooms/B/Chat')));
  });
  test('成員讀取自己營地聊天 → 成功；可以發訊息', async () => {
    await assertSucceeds(get(ref(db('bob'), 'Rooms/B/Chat')));
    await assertSucceeds(push(ref(db('bob'), 'Rooms/B/Chat'), { senderUid: 'bob', text: '你好', timestamp: 2 }));
  });
  test('成員離開營地後再讀聊天 → 拒絕', async () => {
    await assertSucceeds(remove(ref(db('bob'), 'roomMembers/B/bob')));
    await assertFails(get(ref(db('bob'), 'Rooms/B/Chat')));
  });
  test('只在舊成員名單裡（沒有鏡像）→ 讀不到聊天', async () => {
    await assertFails(get(ref(db('olduser'), 'Rooms/B/Chat')));
  });
  test('照片圖片 PhotoBlobs：成員能讀寫，非成員不行', async () => {
    await assertSucceeds(get(ref(db('bob'), 'PhotoBlobs/B/P1')));
    await assertSucceeds(set(ref(db('bob'), 'PhotoBlobs/B/P2'), 'QUJE'));
    await assertFails(get(ref(db('eve'), 'PhotoBlobs/B/P1')));
    await assertFails(set(ref(db('eve'), 'PhotoBlobs/B/P3'), 'QUJF'));
  });
});

describe('切換後舊節點唯讀（修正 5）', () => {
  test('營地底下已搬走的節點：成員能讀、不能寫', async () => {
    await assertSucceeds(get(ref(db('bob'), 'Rooms/B/meta')));
    await assertFails(set(ref(db('bob'), 'Rooms/B/meta/name'), '改名'));
    await assertFails(set(ref(db('bob'), 'Rooms/B/petState/hearts'), 1));
    await assertFails(set(ref(db('bob'), 'Rooms/B/members/eve'), true));
    await assertFails(set(ref(db('bob'), 'Rooms/B/SharedPhotos/P9'), { userId: 'bob' }));
  });
  test('Users、CampCodes、CampProfiles 不能寫', async () => {
    await assertFails(set(ref(db('bob'), 'Users/bob/nickname'), 'Bobby'));
    await assertFails(set(ref(db('bob'), 'CampCodes/NEWONE'), 'B'));
    await assertFails(set(ref(db('bob'), 'CampProfiles/B/name'), '改名'));
    await assertSucceeds(get(ref(db('alice'), 'CampProfiles')));
  });
  test('別的營地寫 friends、guests 舊節點 → 拒絕（已經搬到 Firestore）', async () => {
    await assertFails(set(ref(db('alice'), 'Rooms/B/guests/A'), { from: 'A' }));
    await assertFails(set(ref(db('alice'), 'Rooms/B/friends/A'), { slot: -1 }));
    await assertFails(set(ref(db('alice'), 'Rooms/B/campPostcardTaken/T1'), { from: 'A', at: 1 }));
  });
  test('CampFriendView 舊節點（已經搬到 Firestore friendView）：自己成員能讀、誰都不能寫', async () => {
    await assertSucceeds(get(ref(db('bob'), 'CampFriendView/B/layout')));
    await assertFails(get(ref(db('alice'), 'CampFriendView/B/layout')));
    await assertFails(set(ref(db('bob'), 'CampFriendView/B/layout/scene'), 'meadow'));
    await assertFails(set(ref(db('bob'), 'CampFriendView/B/postcardImg'), '/9j/'));
  });
  test('還可以寫的：聊天、編輯鎖、明信片圖片、檢舉', async () => {
    await assertSucceeds(set(ref(db('bob'), 'Rooms/B/editingBy'), { uid: 'bob' }));
    await assertSucceeds(set(ref(db('alice'), 'Rooms/B/postcardImg/PC2'), { from: 'A', jpg: '/9j/' }));
    await assertFails(set(ref(db('eve'), 'Rooms/B/postcardImg/PC3'), { from: 'A', jpg: '/9j/' }));
    await assertFails(set(ref(db('alice'), 'Rooms/B/postcardImg/PC2'), { from: 'A', jpg: '改' }));
    await assertSucceeds(set(ref(db('eve'), 'Reports/R1'), { reason: 'spam' }));
  });
});
