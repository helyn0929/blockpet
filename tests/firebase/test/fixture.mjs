// 搬遷測試用的 Realtime Database 資料（照現有程式寫入的樣子）。
export const T0 = 1764432000000; // 2025-11-29 16:00 UTC

export function legacyFixture() {
  return {
    Users: {
      alice: { nickname: 'Alice', account: 'alice@example.com', avatarThumb: 'QUJD', avatarBase64: 'OLD', rooms: { ROOM1: true, ROOM2: true } },
      bob: { nickname: 'Bob', account: 'bob@example.com', rooms: { ROOM1: true } },
      carol: { nickname: 'Carol', account: 'carol@example.com', rooms: { ROOM2: true } },
    },
    CampCodes: { K7P2QX: 'ROOM1', M3N8RT: 'ROOM2' },
    CampProfiles: {
      ROOM1: { roomId: 'ROOM1', name: '家人營地', pet: 'BowBow', breed: '牧羊犬', members: 2, top: '美食', country: 'TW', at: T0 },
      ROOM2: { roomId: 'ROOM2', name: '同學營地', pet: 'Nemo', breed: '小丑魚', members: 2, top: '自然', country: 'TW', at: T0 },
    },
    Rooms: {
      ROOM1: {
        meta: { roomId: 'ROOM1', name: '家人營地', petName: 'BowBow', ownerUserId: 'alice', createdAt: '2025-10-01T02:03:04.000Z', lastActiveAt: '2025-11-29T08:00:00.000Z', campCode: 'K7P2QX' },
        members: { alice: true, bob: true },
        petState: { petIndex: 0, hearts: 4.5, heartsAt: T0, startingPhotoCount: 0, currentHealth: 86400, lastUpdateTime: '10/24/2026 9:20:29 PM', bornAt: 0, genStartAt: T0 - 1000, generation: 1 },
        evolution: { type: 'rainbow', main: 2, sub: 3, palette: [1, 2, 3, 4, 5], at: T0, by: 'bob' },
        outfit: { head: 'hat_01' },
        economy: { coins: 230, ledger: { L1: { amount: 5, reason: 'feed', uid: 'alice', timestamp: T0 } } },
        shop: { egg_forest: 1, free_egg_draw: 1 },
        dex: { BowBow: { rainbow: { [`g1_${T0}`]: { gen: 1, at: T0, days: 12, pal: '1,2,3,4,5' } } } },
        decorations: { D1: { itemId: 'tent', gi: 3, gj: 4, x: 1.5, y: -2, rotation: 0, sortingOrder: 0, placedBy: 'alice', createdAt: T0 } },
        campScene: 'meadow',
        roomState: { equippedPetId: '', equippedBgId: 'forest' },
        SharedPhotos: {
          P1: { fileName: 'IMG_0001.jpg', timestamp: '2025-11-30 00:09:59', userId: 'alice', displayName: 'Alice', category: '美食', categoryConfidence: 0.9, categoryVersion: '3', fisheye: false },
          P2: { fileName: 'IMG_0002.jpg', timestamp: '2025-11-30 12:00:00', userId: 'bob', displayName: 'Bob', category: '自然', categoryConfidence: 0.8, categoryVersion: '3', fisheye: true, imageBase64Jpg: 'BIGIMAGE' },
        },
        polaroid: {
          IMG_5f30001_2ejpg: { style: { frame: 'pink' } },
          IMG_5f0001_2ejpg: { style: { frame: 'yellow', filter: 'y2k' }, stickers: { S1: { id: 'heart', x: 0.3, y: 0.4, by: 'bob' } } },
        },
        Chat: { C1: { senderUid: 'alice', text: '嗨', timestamp: 1764432000 } },
        postcardImg: { PC1: '/9j/AAAA' },
        editingBy: { uid: 'alice' },
        friends: { ROOM2: { slot: 0, since: T0, name: '同學營地', trips: 1 } },
        matchOut: { ROOM9: { name: '路人營地', pet: 'X', breed: '', top: '', country: 'JP', members: 1, at: T0 } },
        blocked: { ROOM8: T0 },
        postcards: { PC1: { id: 'PC1', from: 'ROOM2', fromName: '同學營地', fromPet: 'Nemo', fromSlot: 0, kind: 'photo', caption: '', at: T0, visibleAt: T0, arriveAt: T0, homeAt: 0, replied: false, replyTo: '' } },
        sent: { S1: { id: 'S1', to: 'ROOM2', toName: '同學營地', toSlot: 0, arriveAt: T0, homeAt: T0 + 60000, replied: '' } },
        trip: { to: 'ROOM2', toName: '同學營地', toPet: 'Nemo', toSlot: 0, departAt: T0, oneWayMin: 15, stayMin: 30, by: 'alice', petName: 'BowBow' },
        postcardMeta: { drawDay: '2025-11-29', draws: 1, unlocks: 0 },
        departure: { by: 'alice', at: T0, eggId: 'E1', egg: 'egg_forest', breed: 0, petName: 'BowBow', votes: { alice: 'yes' }, waitFrom: { bob: T0 + 5 } },
        eggBasket: { E1: { egg: 'egg_forest', by: 'alice', byName: 'Alice', at: T0 } },
        friendInvites: { OLD: true },
      },
      ROOM2: {
        meta: { roomId: 'ROOM2', name: '同學營地', petName: 'Nemo', ownerUserId: 'carol', createdAt: '2025-11-01T00:00:00.000Z', lastActiveAt: '2025-11-29T00:00:00.000Z', campCode: 'M3N8RT' },
        members: { carol: true, alice: true },
        petState: { petIndex: 2, hearts: 5, heartsAt: T0, egg: 'egg' },
        friends: { ROOM1: { slot: 3, since: T0, name: '家人營地', trips: 0 } },
        guests: { ROOM1: { from: 'ROOM1', fromName: '家人營地', petName: 'BowBow', petIndex: 0, arriveAt: T0, leaveAt: T0 + 1800000 } },
        blockedBy: { ROOM8: T0 },
      },
    },
  };
}
