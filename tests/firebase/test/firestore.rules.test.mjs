// Firestore 安全規則（firebase/firestore.rules）
// 規格第 6 節「權限」＋對照表的邀請碼、好友營地寫入、好友讀取。
import { test, before, after, beforeEach, describe } from 'node:test';
import { assertFails, assertSucceeds } from '@firebase/rules-unit-testing';
import {
  doc, getDoc, getDocs, setDoc, updateDoc, deleteDoc, collection, writeBatch, serverTimestamp, query, limit,
} from 'firebase/firestore';
import { makeEnv, seedFirestore } from './env.mjs';

let env;
const db = (uid) => (uid ? env.authenticatedContext(uid) : env.unauthenticatedContext()).firestore();
const match = { name: '家人營地', pet: 'BowBow', breed: '牧羊犬', top: '美食', country: 'TW', members: 1, at: 1 };

before(async () => { env = await makeEnv(); });
after(async () => { await env.cleanup(); });
beforeEach(async () => {
  await env.clearFirestore();
  await seedFirestore(env, {
    'rooms/A': { roomId: 'A', ownerUserId: 'alice', name: '家人營地' },
    'rooms/A/members/alice': { uid: 'alice', role: 'owner' },
    'rooms/B': { roomId: 'B', ownerUserId: 'bob', name: '同學營地', campCode: 'K7P2QX' },
    'rooms/B/members/bob': { uid: 'bob', role: 'owner' },
    'rooms/C': { roomId: 'C', ownerUserId: 'mallory', name: '路人營地' },
    'rooms/C/members/mallory': { uid: 'mallory', role: 'owner' },
    'inviteCodes/A': { roomId: 'A' },
    'inviteCodes/B': { roomId: 'B' },
    'rooms/B/photos/P1': { userId: 'bob', category: '美食', hit: false, replyCount: 0 },
    'rooms/B/wallet/main': { coins: 100 },
    'rooms/B/state/scene': { campScene: 'forest' },
    'rooms/B/state/shop': { egg_forest: 1 },
    'rooms/B/decorations/D1': { itemId: 'tent', gi: 1, gj: 2 },
    'rooms/B/pets/gen0': { petIndex: 0, hearts: 5 },
    'rooms/B/friendView/layout': { scene: 'forest', petIndex: 0, look: '', items: [] },
    'rooms/B/friendView/postcard': { at: 1, jpg: '/9j/' },
    'rooms/B/friends/A': { slot: 0, since: 1, name: '家人營地', trips: 0 },
    'rooms/A/friends/B': { slot: 0, since: 1, name: '同學營地', trips: 0 },
    'users/alice': { account: 'alice@example.com', rooms: ['A'], activeRoom: 'A' },
    'users/bob': { account: 'bob@example.com', rooms: ['B'], activeRoom: 'B' },
    'users/mallory': { rooms: ['C'], activeRoom: 'C' },
    'users/eve': { rooms: [], activeRoom: 'A' },
    'userCards/bob': { nickname: 'Bob' },
    'campProfiles/B': { name: '同學營地', pet: 'Nemo', breed: '小丑魚', memberCount: 1, top: '自然', country: 'TW', at: 1 },
    'system/migration': { lastRun: 1 },
  });
});

describe('權限（規格第 6 節）', () => {
  test('非成員讀取某營地照片紀錄 → 拒絕', async () => {
    await assertFails(getDoc(doc(db('eve'), 'rooms/B/photos/P1')));
    await assertFails(getDocs(collection(db('alice'), 'rooms/B/photos'))); // 好友也不行
  });
  test('成員讀取自己營地照片紀錄 → 成功', async () => {
    await assertSucceeds(getDoc(doc(db('bob'), 'rooms/B/photos/P1')));
    await assertSucceeds(getDocs(collection(db('bob'), 'rooms/B/photos')));
  });
  test('成員離開營地後再讀照片紀錄 → 拒絕', async () => {
    await assertSucceeds(deleteDoc(doc(db('bob'), 'rooms/B/members/bob')));
    await assertFails(getDoc(doc(db('bob'), 'rooms/B/photos/P1')));
  });
  test('營地本身只有成員能讀；公開營地資料登入者都能讀、能查詢', async () => {
    await assertFails(getDoc(doc(db('alice'), 'rooms/B')));
    await assertSucceeds(getDoc(doc(db('bob'), 'rooms/B')));
    await assertSucceeds(getDoc(doc(db('eve'), 'campProfiles/B')));
    await assertSucceeds(getDocs(query(collection(db('eve'), 'campProfiles'), limit(200))));
    await assertFails(getDoc(doc(db(null), 'campProfiles/B')));
  });
  test('公開欄位以外不能寫進 campProfiles', async () => {
    await assertFails(updateDoc(doc(db('bob'), 'campProfiles/B'), { ownerUserId: 'bob' }));
    await assertSucceeds(updateDoc(doc(db('bob'), 'campProfiles/B'), { memberCount: 2 }));
    await assertFails(updateDoc(doc(db('alice'), 'campProfiles/B'), { memberCount: 9 }));
  });
  test('非成員不能寫營地資料', async () => {
    await assertFails(setDoc(doc(db('eve'), 'rooms/B/wallet/main'), { coins: 99999 }));
    await assertFails(setDoc(doc(db('alice'), 'rooms/B/photos/X'), { userId: 'alice' }));
  });
  test('玩家資料：users 只有本人；userCards 登入者可讀、只放暱稱和小頭像', async () => {
    await assertFails(getDoc(doc(db('alice'), 'users/bob')));
    await assertSucceeds(getDoc(doc(db('bob'), 'users/bob')));
    await assertSucceeds(getDoc(doc(db('alice'), 'userCards/bob')));
    await assertFails(setDoc(doc(db('bob'), 'userCards/bob'), { nickname: 'Bob', account: 'bob@example.com' }));
    await assertSucceeds(setDoc(doc(db('bob'), 'userCards/bob'), { nickname: 'Bobby', avatarThumb: 'QUJD' }));
    await assertFails(setDoc(doc(db('alice'), 'userCards/bob'), { nickname: '冒充' }));
  });
  test('搬遷紀錄 system/migration 玩家不能讀寫', async () => {
    await assertFails(getDoc(doc(db('bob'), 'system/migration')));
    await assertFails(setDoc(doc(db('bob'), 'system/migration'), { cutoverAt: null }));
  });
});

describe('邀請碼與加入營地（修正 3）', () => {
  const join = (uid, room, code, extra = {}) =>
    setDoc(doc(db(uid), `rooms/${room}/members/${uid}`), { uid, role: 'member', code, joinedAt: serverTimestamp(), ...extra });

  test('登入者可以讀單筆邀請碼，不能列出全部', async () => {
    await assertSucceeds(getDoc(doc(db('eve'), 'inviteCodes/B')));
    await assertFails(getDocs(collection(db('eve'), 'inviteCodes')));
    await assertFails(getDoc(doc(db(null), 'inviteCodes/B')));
  });
  test('用對的邀請碼加入 → 成功，之後能讀營地', async () => {
    await assertSucceeds(join('eve', 'B', 'B'));
    await assertSucceeds(getDoc(doc(db('eve'), 'rooms/B/photos/P1')));
  });
  test('邀請碼指向別的營地 → 拒絕', async () => {
    await assertFails(join('eve', 'B', 'A'));
    await assertFails(join('eve', 'B', 'NOPE'));
  });
  test('不能自己當 owner、不能加別人、不能改角色', async () => {
    await assertFails(join('eve', 'B', 'B', { role: 'owner' }));
    await assertFails(setDoc(doc(db('eve'), 'rooms/B/members/zoe'), { uid: 'zoe', role: 'member', code: 'B', joinedAt: serverTimestamp() }));
    await assertFails(updateDoc(doc(db('bob'), 'rooms/B/members/bob'), { role: 'member' }));
    await assertFails(deleteDoc(doc(db('bob'), 'rooms/A/members/alice')));
  });
  test('加入時間要用伺服器時間', async () => {
    await assertFails(join('eve', 'B', 'B', { joinedAt: new Date(0) }));
  });
  test('建立新營地：營地、owner 成員、邀請碼同一批寫入 → 成功；搶已存在的營地 → 拒絕', async () => {
    const d = db('eve');
    const b = writeBatch(d);
    b.set(doc(d, 'rooms/N'), { roomId: 'N', ownerUserId: 'eve', name: '新營地' });
    b.set(doc(d, 'rooms/N/members/eve'), { uid: 'eve', role: 'owner', joinedAt: serverTimestamp() });
    b.set(doc(d, 'inviteCodes/N'), { roomId: 'N' });
    await assertSucceeds(b.commit());

    const b2 = writeBatch(d);
    b2.set(doc(d, 'rooms/B'), { roomId: 'B', ownerUserId: 'eve' });
    b2.set(doc(d, 'rooms/B/members/eve'), { uid: 'eve', role: 'owner', joinedAt: serverTimestamp() });
    await assertFails(b2.commit());
  });
  test('不能登記指向別人營地的邀請碼', async () => {
    await assertFails(setDoc(doc(db('eve'), 'inviteCodes/HIJACK'), { roomId: 'B' }));
  });
});

describe('別的營地會寫進來的（修正 2）', () => {
  test('matchIn：A 的成員可以寫 B/matchIn/A；冒用別的營地、被封鎖、多的欄位 → 拒絕', async () => {
    await assertSucceeds(setDoc(doc(db('alice'), 'rooms/B/matchIn/A'), match));
    await assertFails(setDoc(doc(db('alice'), 'rooms/B/matchIn/C'), match));
    await assertFails(setDoc(doc(db('alice'), 'rooms/B/matchIn/A'), { ...match, coins: 1 }));
    await seedFirestore(env, { 'rooms/B/blocked/A': { at: 1 } });
    await assertFails(setDoc(doc(db('alice'), 'rooms/B/matchIn/A'), match));
  });
  test('matchOut：A 只能刪 B 那邊的 matchOut/A', async () => {
    await seedFirestore(env, { 'rooms/B/matchOut/A': match });
    await assertFails(setDoc(doc(db('alice'), 'rooms/B/matchOut/A'), match));
    await assertSucceeds(deleteDoc(doc(db('alice'), 'rooms/B/matchOut/A')));
  });
  test('friends：B 先按過加好友才能建立，slot 必須是 -1', async () => {
    await assertFails(setDoc(doc(db('mallory'), 'rooms/B/friends/C'), { slot: -1, since: 1, name: '路人營地', trips: 0 }));
    await seedFirestore(env, { 'rooms/B/matchOut/C': match });
    await assertFails(setDoc(doc(db('mallory'), 'rooms/B/friends/C'), { slot: 2, since: 1, name: '路人營地', trips: 0 }));
    await assertSucceeds(setDoc(doc(db('mallory'), 'rooms/B/friends/C'), { slot: -1, since: 1, name: '路人營地', trips: 0 }));
  });
  test('成為好友的整批寫入（AcceptMatch）會過', async () => {
    await seedFirestore(env, { 'rooms/B/matchOut/C': match, 'rooms/C/matchIn/B': match });
    const d = db('mallory');
    const b = writeBatch(d);
    b.set(doc(d, 'rooms/C/friends/B'), { slot: 0, since: 1, name: '同學營地', trips: 0 });
    b.set(doc(d, 'rooms/B/friends/C'), { slot: -1, since: 1, name: '路人營地', trips: 0 });
    b.delete(doc(d, 'rooms/C/matchIn/B'));
    b.delete(doc(d, 'rooms/B/matchOut/C'));
    b.delete(doc(d, 'rooms/B/matchIn/C'));
    await assertSucceeds(b.commit());
  });
  test('封鎖：可以寫 blockedBy、刪對方那邊的 friends/A', async () => {
    await assertSucceeds(setDoc(doc(db('alice'), 'rooms/B/blockedBy/A'), { at: 1 }));
    await assertFails(setDoc(doc(db('alice'), 'rooms/B/blockedBy/A'), { at: 2 }));
    await assertSucceeds(deleteDoc(doc(db('alice'), 'rooms/B/friends/A')));
  });
  test('guests：只有好友能來作客', async () => {
    const g = (from) => ({ from, fromName: 'x', petName: 'BowBow', petIndex: 0, arriveAt: 1, leaveAt: 2 });
    await assertSucceeds(setDoc(doc(db('alice'), 'rooms/B/guests/A'), g('A')));
    await assertFails(setDoc(doc(db('mallory'), 'rooms/B/guests/C'), g('C')));
    await assertSucceeds(deleteDoc(doc(db('alice'), 'rooms/B/guests/A')));
  });
  test('postcards：好友只能寄（建立），不能改；from 要是自己的營地', async () => {
    const pc = (from) => ({ id: 'PC1', from, fromName: 'x', kind: 'photo', at: 1 });
    await assertSucceeds(setDoc(doc(db('alice'), 'rooms/B/postcards/PC1'), pc('A')));
    await assertFails(updateDoc(doc(db('alice'), 'rooms/B/postcards/PC1'), { caption: '改' }));
    await assertFails(deleteDoc(doc(db('alice'), 'rooms/B/postcards/PC1')));
    await assertFails(setDoc(doc(db('alice'), 'rooms/B/postcards/PC2'), pc('C')));
    await assertFails(setDoc(doc(db('mallory'), 'rooms/B/postcards/PC3'), pc('C')));
    await assertSucceeds(updateDoc(doc(db('bob'), 'rooms/B/postcards/PC1'), { replied: true }));
  });
  test('campPostcardTaken：好友帶走營地明信片只能記一次，欄位只有 from、at', async () => {
    await assertSucceeds(setDoc(doc(db('alice'), 'rooms/B/campPostcardTaken/T1'), { from: 'A', at: 1 }));
    await assertFails(setDoc(doc(db('alice'), 'rooms/B/campPostcardTaken/T1'), { from: 'A', at: 2 }), '不能改');
    await assertFails(deleteDoc(doc(db('alice'), 'rooms/B/campPostcardTaken/T1')));
    await assertFails(setDoc(doc(db('alice'), 'rooms/B/campPostcardTaken/T2'), { from: 'C', at: 1 }), '冒用別的營地');
    await assertFails(setDoc(doc(db('mallory'), 'rooms/B/campPostcardTaken/T3'), { from: 'C', at: 1 }), '不是好友');
    await assertFails(setDoc(doc(db('alice'), 'rooms/B/campPostcardTaken/T4'), { from: 'A', at: 1, extra: 1 }), '多的欄位');
    await assertFails(getDocs(collection(db('alice'), 'rooms/B/campPostcardTaken')), '被帶走幾次只有自己營地看得到');
    await assertSucceeds(getDocs(collection(db('bob'), 'rooms/B/campPostcardTaken')));
  });
  test('別的營地不能讀這些子集合', async () => {
    await assertFails(getDocs(collection(db('alice'), 'rooms/B/matchIn')));
    await assertFails(getDocs(collection(db('alice'), 'rooms/B/postcards')));
  });
});

describe('好友可以讀的：場景、家具、寵物', () => {
  test('好友營地的成員 → 可以讀', async () => {
    await assertSucceeds(getDoc(doc(db('alice'), 'rooms/B/state/scene')));
    await assertSucceeds(getDocs(collection(db('alice'), 'rooms/B/decorations')));
    await assertSucceeds(getDocs(collection(db('alice'), 'rooms/B/pets')));
    await assertSucceeds(getDoc(doc(db('alice'), 'rooms/B/friendView/layout')));
    await assertSucceeds(getDoc(doc(db('alice'), 'rooms/B/friendView/postcard')));
  });
  test('friendView：好友只能讀、不能寫；自己成員能寫；不是好友不能讀', async () => {
    await assertFails(setDoc(doc(db('alice'), 'rooms/B/friendView/layout'), { scene: 'meadow' }));
    await assertSucceeds(setDoc(doc(db('bob'), 'rooms/B/friendView/postcard'), { at: 2, jpg: '/9j/' }));
    await assertFails(getDoc(doc(db('mallory'), 'rooms/B/friendView/layout')));
    await assertFails(getDoc(doc(db('eve'), 'rooms/B/friendView/postcard')));
  });
  test('其他東西還是不行（錢包、商店、成員）', async () => {
    await assertFails(getDoc(doc(db('alice'), 'rooms/B/wallet/main')));
    await assertFails(getDoc(doc(db('alice'), 'rooms/B/state/shop')));
    await assertFails(getDocs(collection(db('alice'), 'rooms/B/members')));
  });
  test('不是好友 → 不行；activeRoom 亂寫成好友營地也不行', async () => {
    await assertFails(getDoc(doc(db('mallory'), 'rooms/B/state/scene')));
    await assertFails(getDoc(doc(db('eve'), 'rooms/B/state/scene')));
  });
  test('好友解除後 → 不行', async () => {
    await assertSucceeds(deleteDoc(doc(db('bob'), 'rooms/B/friends/A')));
    await assertFails(getDocs(collection(db('alice'), 'rooms/B/pets')));
  });
});
