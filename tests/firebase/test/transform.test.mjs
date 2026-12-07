// 搬遷對照（純函式，不需要模擬器）：tools/migrate/lib/transform.mjs
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { planMigration, parseTimeString, toTime, photoKey } from '../../../tools/migrate/lib/transform.mjs';
import { legacyFixture, T0 } from './fixture.mjs';

const docOf = (plan, path) => plan.docs.find((d) => d.path === path)?.data;

test('舊照片的當地時間字串當成台灣時間（+08:00）', () => {
  assert.equal(parseTimeString('2025-11-30 00:09:59').toISOString(), '2025-11-29T16:09:59.000Z');
  assert.equal(parseTimeString('2025-10-01T02:03:04.000Z').toISOString(), '2025-10-01T02:03:04.000Z');
  assert.equal(parseTimeString('10/24/2026 9:20:29 PM'), null);
});

test('時間：毫秒轉 Date、0 不寫、看不懂的保留並警告', () => {
  const w = [];
  assert.equal(toTime(T0, 'x', (m) => w.push(m)).getTime(), T0);
  assert.equal(toTime(0, 'x', (m) => w.push(m)), undefined);
  assert.equal(toTime('亂寫', 'x', (m) => w.push(m)), '亂寫');
  assert.equal(w.length, 1);
});

test('拍立得照片鍵和 C# PolaroidRules.PhotoKey 一樣', () => {
  assert.equal(photoKey('IMG_0001.jpg'), 'IMG_5f0001_2ejpg');
});

test('玩家：users 只有 account、rooms；userCards 只有 nickname、avatarThumb；舊頭像不搬', () => {
  const p = planMigration(legacyFixture());
  assert.deepEqual(docOf(p, 'users/alice'), { account: 'alice@example.com', rooms: ['ROOM1', 'ROOM2'] });
  assert.deepEqual(docOf(p, 'userCards/alice'), { nickname: 'Alice', avatarThumb: 'QUJD' });
  assert.deepEqual(docOf(p, 'userCards/bob'), { nickname: 'Bob' });
});

test('營地、成員、邀請碼（＝營地 ID）、營地代碼、公開資料', () => {
  const p = planMigration(legacyFixture());
  const r = docOf(p, 'rooms/ROOM1');
  assert.equal(r.name, '家人營地');
  assert.equal(r.memberCount, 2);
  assert.equal(r.currentPet, 'gen1');
  assert.equal(r.createdAt.toISOString(), '2025-10-01T02:03:04.000Z');
  assert.deepEqual(docOf(p, 'rooms/ROOM1/members/alice'), { uid: 'alice', role: 'owner' });
  assert.deepEqual(docOf(p, 'rooms/ROOM1/members/bob'), { uid: 'bob', role: 'member' });
  assert.deepEqual(docOf(p, 'inviteCodes/ROOM1'), { roomId: 'ROOM1' });
  assert.deepEqual(docOf(p, 'campCodes/K7P2QX'), { roomId: 'ROOM1' });
  const prof = docOf(p, 'campProfiles/ROOM1');
  assert.deepEqual(Object.keys(prof).sort(), ['at', 'breed', 'country', 'memberCount', 'name', 'pet', 'top']);
  assert.equal(prof.memberCount, 2);
  assert.equal(p.roomMembers['ROOM1/bob'], true);
  assert.equal(p.roomMembers['ROOM2/alice'], true);
});

test('寵物：一代一份，進化、穿搭併進去，舊欄位不搬，0 的時間不寫', () => {
  const p = planMigration(legacyFixture());
  const pet = docOf(p, 'rooms/ROOM1/pets/gen1');
  assert.equal(pet.hearts, 4.5);
  assert.equal(pet.heartsAt.getTime(), T0);
  assert.equal(pet.bornAt, undefined);
  assert.equal(pet.currentHealth, undefined);
  assert.equal(pet.lastUpdateTime, undefined);
  assert.equal(pet.generation, undefined);
  assert.equal(pet.evolution.at.getTime(), T0);
  assert.deepEqual(pet.outfit, { head: 'hat_01' });
  assert.equal(docOf(p, 'rooms/ROOM2/pets/gen0').egg, 'egg');
});

test('照片：不搬圖片、補 hit=false 和 replyCount=0、時間轉台灣時間、拍立得併進照片', () => {
  const p = planMigration(legacyFixture());
  const p1 = docOf(p, 'rooms/ROOM1/photos/P1');
  const p2 = docOf(p, 'rooms/ROOM1/photos/P2');
  assert.equal(p2.imageBase64Jpg, undefined);
  assert.equal(p1.hit, false);
  assert.equal(p1.replyCount, 0);
  assert.equal(p1.timestamp.toISOString(), '2025-11-29T16:09:59.000Z');
  assert.deepEqual(p1.polaroid.style, { frame: 'yellow', filter: 'y2k' });
  assert.equal(p2.polaroid, undefined);
  // 找不到照片的拍立得另外放
  assert.deepEqual(docOf(p, 'rooms/ROOM1/polaroidOrphans/IMG_5f30001_2ejpg'), { style: { frame: 'pink' } });
});

test('錢包、帳本、圖鑑、商店、場景、送寵物出發（waitFrom 也轉時間）', () => {
  const p = planMigration(legacyFixture());
  assert.deepEqual(docOf(p, 'rooms/ROOM1/wallet/main'), { coins: 230 });
  assert.equal(docOf(p, 'rooms/ROOM1/ledger/L1').timestamp.getTime(), T0);
  const dex = docOf(p, `rooms/ROOM1/dex/BowBow__rainbow__g1_${T0}`);
  assert.equal(dex.series, 'BowBow');
  assert.equal(dex.type, 'rainbow');
  assert.equal(dex.pal, '1,2,3,4,5');
  assert.deepEqual(docOf(p, 'rooms/ROOM1/state/shop'), { egg_forest: 1, free_egg_draw: 1 });
  assert.deepEqual(docOf(p, 'rooms/ROOM1/state/scene'), { campScene: 'meadow' });
  const dep = docOf(p, 'rooms/ROOM1/state/departure');
  assert.equal(dep.waitFrom.bob.getTime(), T0 + 5);
  assert.deepEqual(dep.votes, { alice: 'yes' });
});

test('明信片與旅行：子集合、單一時間值包成 { at }', () => {
  const p = planMigration(legacyFixture());
  assert.equal(docOf(p, 'rooms/ROOM1/blocked/ROOM8').at.getTime(), T0);
  assert.equal(docOf(p, 'rooms/ROOM2/blockedBy/ROOM8').at.getTime(), T0);
  assert.equal(docOf(p, 'rooms/ROOM1/postcards/PC1').homeAt, undefined);
  assert.equal(docOf(p, 'rooms/ROOM2/guests/ROOM1').leaveAt.getTime(), T0 + 1800000);
  assert.equal(docOf(p, 'rooms/ROOM1/state/trip').departAt.getTime(), T0);
});

test('留在 Realtime Database 的不搬；沒對應到的列出來', () => {
  const p = planMigration(legacyFixture());
  assert.ok(!p.docs.some((d) => /\/(Chat|postcardImg|editingBy)\b/.test(d.path)));
  assert.deepEqual(p.unmapped, ['Rooms/ROOM1/friendInvites']);
});

test('數量', () => {
  const p = planMigration(legacyFixture());
  assert.equal(p.counts.users, 3);
  assert.equal(p.counts.rooms, 2);
  assert.equal(p.counts.members, 4);
  assert.equal(p.counts.inviteCodes, 2);
  assert.equal(p.counts.photos, 2);
});
